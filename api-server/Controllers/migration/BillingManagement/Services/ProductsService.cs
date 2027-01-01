using db_model.Companies;
using db_model.BillingManagement;
using db_model.Contacts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.BillingManagement
{
	public interface IProductsService
	{
		/// <summary>The reference lists (categories with their two facts, pricing units, service levels).</summary>
		Task<ProductLookupsDto> GetLookupsAsync(CancellationToken cancellationToken);

		/// <summary>The company's products with their tiers, by SKU. Empty for the public company.</summary>
		Task<List<ProductDto>> ListAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>NoCompany, VendorNotFound or SkuTaken on failure.</summary>
		Task<BillingManagementResult<ProductDto>> CreateAsync(int companyId, int userId, ProductCreateDto request, CancellationToken cancellationToken);

		/// <summary>NoCompany, ProductNotFound (also another company's product), ProductChanged, VendorNotFound or SkuTaken on failure.</summary>
		Task<BillingManagementResult<ProductDto>> UpdateAsync(int companyId, int userId, int id, ProductPutDto request, CancellationToken cancellationToken);

		/// <summary>Adds the good rows of a CSV file in one transaction and names the others; never changes a product. NoCompany, or SkuTaken when someone took a SKU meanwhile: nothing is saved then.</summary>
		Task<BillingManagementResult<ProductImportResultDto>> ImportAsync(int companyId, int userId, ProductImportDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The seller company's product catalog. A product and its tiers are written in one transaction; the tiers are replaced as a whole. Nothing deletes a product, and nothing runs outside a request.
	/// An update must carry the Version (exact LatestUpdate ticks) the client loaded: any different value answers ProductChanged. A tier-only change still updates the product row so the token moves.
	/// </summary>
	public sealed partial class ProductsService : IProductsService
	{
		public ProductsService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<ProductLookupsDto> GetLookupsAsync(CancellationToken cancellationToken)
		{
			var categories = await mRepository.GetQueryable<ProductCategory>().AsNoTracking().OrderBy(c => c.Id).Select(c => new ProductCategoryDto { Id = c.Id, Name = c.Name, IsRecurring = c.IsRecurring, IsPhysical = c.IsPhysical }).ToListAsync(cancellationToken);
			var units = await mRepository.GetQueryable<PricingUnit>().AsNoTracking().OrderBy(u => u.Id).Select(u => new PricingUnitDto { Id = u.Id, Name = u.Name }).ToListAsync(cancellationToken);
			var levels = await mRepository.GetQueryable<ProductServiceLevel>().AsNoTracking().OrderBy(l => l.Id).Select(l => new ServiceLevelDto { Id = l.Id, Name = l.Name }).ToListAsync(cancellationToken);
			return new ProductLookupsDto { Categories = categories, PricingUnits = units, ServiceLevels = levels };
		}

		public async Task<List<ProductDto>> ListAsync(int companyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return [];
			// Two queries, no per-row query: the products with the vendor's current name, then all their tiers.
			var rows = await (from p in mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId).AsNoTracking()
							  join v in mRepository.GetQueryable<Company>().AsNoTracking() on p.VendorCompanyId equals v.Id into vendors
							  from v in vendors.DefaultIfEmpty()
							  orderby p.Sku
							  select new { Product = p, VendorName = v == null ? null : v.Name }).ToListAsync(cancellationToken);
			var tiers = await (from t in mRepository.GetQueryable<PriceTier>().AsNoTracking()
							   join p in mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId) on t.ProductId equals p.Id
							   select t).ToListAsync(cancellationToken);
			var byProduct = tiers.ToLookup(t => t.ProductId);
			var unpriced = (await (from d in mRepository.GetQueryable<BillingProductDetail>(d => d.PriceNotSet)
								   join p in mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId) on d.ProductId equals p.Id
								   select d.ProductId).ToListAsync(cancellationToken)).ToHashSet();
			var onHand = await StockOnHand.ReadAsync(mRepository, companyId, cancellationToken);
			return rows.Select(r =>
			{
				var dto = ProductRules.ToDto(r.Product, r.VendorName, byProduct[r.Product.Id], unpriced.Contains(r.Product.Id));
				dto.OnHand = onHand.TryGetValue(r.Product.Id, out var n) ? n : null;
				return dto;
			}).ToList();
		}

		public async Task<BillingManagementResult<ProductDto>> CreateAsync(int companyId, int userId, ProductCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return BillingManagementResult<ProductDto>.Fail(BillingManagementOutcome.NoCompany);
			if (request.VendorCompanyId is { } vendorId && !await IsVisibleVendorAsync(companyId, userId, vendorId, cancellationToken))
				return BillingManagementResult<ProductDto>.Fail(BillingManagementOutcome.VendorNotFound);
			var db = mRepository.DbContext;
			Product? saved = null;
			try
			{
				// The block may run again (execution strategy), hence the cleared tracker and the entity built inside it.
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					var row = NewProduct(companyId, request);
					mRepository.Create(row);
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
					saved = row;
				});
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && ProductRules.MapConstraint(pg) is { } outcome)
			{
				db.ChangeTracker.Clear();
				return BillingManagementResult<ProductDto>.Fail(outcome);
			}
			return BillingManagementResult<ProductDto>.Ok(await ToDtoAsync(saved!, cancellationToken));
		}

		public async Task<BillingManagementResult<ProductDto>> UpdateAsync(int companyId, int userId, int id, ProductPutDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return BillingManagementResult<ProductDto>.Fail(BillingManagementOutcome.NoCompany);
			var db = mRepository.DbContext;
			BillingManagementOutcome failure = BillingManagementOutcome.Done;
			Product? saved = null;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					failure = BillingManagementOutcome.Done;
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The 404 comes first, so another company's product never answers 409. The row is locked: the catalog page writes it too.
					var row = (await db.Set<Product>().FromSql($"SELECT * FROM bill_product WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
					if (row == null) { failure = BillingManagementOutcome.ProductNotFound; return; }
					if (!ProductRules.TryParseVersion(request.Version, out var ticks) || DateTime.SpecifyKind(row.LatestUpdate, DateTimeKind.Utc).Ticks != ticks) { failure = BillingManagementOutcome.ProductChanged; return; }
					// The SKU is permanent: it is set on creation only.
					if (!string.Equals(request.Sku?.Trim(), row.Sku.Trim(), StringComparison.OrdinalIgnoreCase)) { failure = BillingManagementOutcome.SkuPermanent; return; }
					// Only a changed vendor is re-checked, so an old product with a since-retyped vendor can still be edited.
					if (request.VendorCompanyId is { } vendorId && vendorId != row.VendorCompanyId && !await IsVisibleVendorAsync(companyId, userId, vendorId, cancellationToken))
					{
						failure = BillingManagementOutcome.VendorNotFound;
						return;
					}
					// Of the catalog page's details only "no price yet" is touched: a price above 0 ends it.
					var detail = await mRepository.GetQueryable<BillingProductDetail>(d => d.ProductId == id).SingleOrDefaultAsync(cancellationToken);
					var oldTiers = await mRepository.GetQueryable<PriceTier>(t => t.ProductId == id).AsNoTracking().ToListAsync(cancellationToken);
					var before = ProductPriceHistory.Prices.Of(row.Price, detail?.PriceNotSet == true, oldTiers);
					Apply(row, request);
					if (detail is { PriceNotSet: true } && row.Price > 0) detail.PriceNotSet = false;
					// A change of the tiers alone must still update the product row, so its LatestUpdate (the trigger) moves.
					db.Entry(row).Property(p => p.Name).IsModified = true;
					// The unique index is not deferrable, so the old tiers go first (set-based), then the new ones are added.
					await mRepository.GetQueryable<PriceTier>(t => t.ProductId == row.Id).ExecuteDeleteAsync(cancellationToken);
					row.Tiers = NewTiers(request);
					foreach (var t in row.Tiers) t.ProductId = row.Id;
					foreach (var t in row.Tiers) mRepository.Create(t);
					ProductPriceHistory.Add(mRepository, row.Id, userId, mTime.GetUtcNow().UtcDateTime, before, ProductPriceHistory.Prices.Of(row.Price, detail?.PriceNotSet == true, row.Tiers));
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
					saved = row;
				});
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return BillingManagementResult<ProductDto>.Fail(BillingManagementOutcome.ProductChanged);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && ProductRules.MapConstraint(pg) is { } outcome)
			{
				db.ChangeTracker.Clear();
				return BillingManagementResult<ProductDto>.Fail(outcome);
			}
			if (failure != BillingManagementOutcome.Done) return BillingManagementResult<ProductDto>.Fail(failure);
			return BillingManagementResult<ProductDto>.Ok(await ToDtoAsync(saved!, cancellationToken));
		}

		/// <summary>Sets the fields of the form on the row, all but the SKU: trimmed, empty optionals null, Account level forces one license.</summary>
		private static void Apply(Product row, ProductWriteDto d)
		{
			row.Name = d.Name!.Trim();
			row.Description = ProductRules.Normalize(d.Description);
			row.CategoryId = d.CategoryId;
			row.Price = d.Price ?? 0m;
			row.Unit = ProductRules.Normalize(d.Unit) ?? "each";
			row.IsActive = d.IsActive;
			row.ServiceLevelId = d.ServiceLevelId;
			row.MaxLicenses = d.ServiceLevelId == ProductServiceLevel.PerUser ? d.MaxLicenses!.Value : 1;
			row.VendorCompanyId = d.VendorCompanyId;
			row.VendorContact = ProductRules.Normalize(d.VendorContact);
			row.VendorPhone = ProductRules.Normalize(d.VendorPhone);
		}

		private static List<PriceTier> NewTiers(ProductWriteDto d) =>
			(d.Tiers ?? []).Select(t => new PriceTier { PricingUnitId = t.PricingUnitId, FromQty = t.FromQty, ToQty = t.ToQty, WholesalePrice = t.WholesalePrice, RetailPrice = t.RetailPrice }).ToList();

		/// <summary>One query: a Contacts company link the caller can see (company-wide, or private to the caller) whose company has type Vendor.</summary>
		private Task<bool> IsVisibleVendorAsync(int companyId, int userId, int vendorId, CancellationToken cancellationToken) =>
			VisibleVendors(companyId, userId).Where(c => c.ContactCompanyId == vendorId).AnyAsync(cancellationToken);

		private IQueryable<CompanyContact> VisibleVendors(int companyId, int userId) =>
			from c in mRepository.GetQueryable<CompanyContact>(c => c.OwnerCompanyId == companyId && (c.OwnerUserId == null || c.OwnerUserId == userId)).AsNoTracking()
			join i in mRepository.GetQueryable<CompanyInfo>(i => i.TypeId == CompanyType.Vendor).AsNoTracking() on c.ContactCompanyId equals i.CompanyId
			select c;

		/// <summary>The row of a new product with its tiers. Shared by the add and the import.</summary>
		private Product NewProduct(int companyId, ProductCreateDto request)
		{
			var row = new Product { SellerCompanyId = companyId, CreationDate = mTime.GetUtcNow().UtcDateTime };
			Apply(row, request);
			row.Sku = request.Sku!.Trim().ToUpperInvariant();
			row.Tiers = NewTiers(request);
			return row;
		}

		private async Task<ProductDto> ToDtoAsync(Product row, CancellationToken cancellationToken)
		{
			string? vendorName = null;
			if (row.VendorCompanyId is { } vendorId)
				vendorName = await mRepository.GetQueryable<Company>(c => c.Id == vendorId).AsNoTracking().Select(c => c.Name).SingleOrDefaultAsync(cancellationToken);
			var priceNotSet = await mRepository.GetQueryable<BillingProductDetail>(d => d.ProductId == row.Id && d.PriceNotSet).AnyAsync(cancellationToken);
			var dto = ProductRules.ToDto(row, vendorName, row.Tiers, priceNotSet);
			dto.OnHand = (await StockOnHand.ReadAsync(mRepository, row.SellerCompanyId, cancellationToken)).TryGetValue(row.Id, out var n) ? n : null;
			return dto;
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
