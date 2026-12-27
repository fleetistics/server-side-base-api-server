using api_server.Inventory;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.BillingManagement
{
	public enum CatalogOutcome
	{
		Done,
		/// <summary>400 <c>ValidationFailed</c> with field errors.</summary>
		Invalid,
		/// <summary>404 <c>ProductNotFound</c> (also another company's).</summary>
		ItemNotFound,
		/// <summary>409 <c>ProductChanged</c>.</summary>
		ItemChanged,
		/// <summary>409 <c>SkuTaken</c>: another product took the SKU while this one was saved.</summary>
		SkuTaken,
		/// <summary>409 <c>SectionsChanged</c>.</summary>
		SectionsChanged,
		/// <summary>409 <c>SectionInUse</c>: a removed section still has items, or a promotion code names it.</summary>
		SectionInUse,
	}

	public sealed record CatalogResult<T>(CatalogOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null, string? Section = null, string? Code = null)
	{
		public static CatalogResult<T> Ok(T value) => new(CatalogOutcome.Done, value);
		public static CatalogResult<T> Fail(CatalogOutcome outcome) => new(outcome);
		public static CatalogResult<T> Invalid(Dictionary<string, string[]> errors) => new(CatalogOutcome.Invalid, Errors: errors);
	}

	public interface ICatalogService
	{
		/// <summary>The company's sections in order and all its products with their details.</summary>
		Task<CatalogDto> GetAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>Null when the company has no such product.</summary>
		Task<CatalogPriceHistoryDto?> HistoryAsync(int companyId, int id, CancellationToken cancellationToken);
		Task<CatalogResult<CatalogItemDto>> CreateAsync(int companyId, int userId, CatalogItemWriteDto request, CancellationToken cancellationToken);
		Task<CatalogResult<CatalogItemDto>> UpdateAsync(int companyId, int userId, int id, CatalogItemWriteDto request, CancellationToken cancellationToken);
		Task<CatalogResult<CatalogItemDto>> SetActiveAsync(int companyId, int id, CatalogActiveDto request, CancellationToken cancellationToken);
		Task<CatalogResult<List<CatalogSectionDto>>> SaveSectionsAsync(int companyId, CatalogSectionsSaveDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The catalog page over the company's products. A product, its details, tiers and price history are written in one transaction with the product row locked, and the product row is
	/// always updated, so its LatestUpdate is the version for this page and the Billing page. Item and section writes of one company also take its advisory lock (SKUs, sections).
	/// </summary>
	public sealed class CatalogService : ICatalogService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the catalog. The second key is the company id.</summary>
		/// <remarks>A promotion code that names sections takes it too, so none of them is removed while the code is saved.</remarks>
		internal const int LockClass = 0x43544C47;
		private const int HistoryRows = 50;

		public CatalogService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<CatalogDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			return new CatalogDto { Sections = await SectionsAsync(companyId, cancellationToken), Items = await ItemsAsync(companyId, null, cancellationToken) };
		}

		public async Task<CatalogPriceHistoryDto?> HistoryAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			if (!await mRepository.GetQueryable<Product>(p => p.Id == id && p.SellerCompanyId == companyId).AnyAsync(cancellationToken)) return null;
			var changes = mRepository.GetQueryable<BillingProductPriceChange>(c => c.ProductId == id).AsNoTracking();
			var rows = await (from c in changes
							  join u0 in mRepository.GetQueryable<User>().AsNoTracking() on c.UserId equals u0.Id into users
							  from u in users.DefaultIfEmpty()
							  orderby c.Date descending, c.Id descending
							  select new { Change = c, u.DisplayName, u.FirstName, u.LastName, u.UserName }).Take(HistoryRows).ToListAsync(cancellationToken);
			return new CatalogPriceHistoryDto
			{
				Total = await changes.CountAsync(cancellationToken),
				Changes = rows.Select(r => new CatalogPriceChangeDto
				{
					Date = DateTime.SpecifyKind(r.Change.Date, DateTimeKind.Utc), UserName = QuoteRules.PersonName(null, null, r.DisplayName, r.FirstName, r.LastName, r.UserName),
					PricingUnitId = r.Change.PricingUnitId, FromQty = r.Change.FromQty, OldPrice = r.Change.OldPrice, NewPrice = r.Change.NewPrice,
				}).ToList(),
			};
		}

		public Task<CatalogResult<CatalogItemDto>> CreateAsync(int companyId, int userId, CatalogItemWriteDto request, CancellationToken cancellationToken) =>
			SaveAsync(companyId, userId, null, request, cancellationToken);

		public Task<CatalogResult<CatalogItemDto>> UpdateAsync(int companyId, int userId, int id, CatalogItemWriteDto request, CancellationToken cancellationToken) =>
			SaveAsync(companyId, userId, id, request, cancellationToken);

		private async Task<CatalogResult<CatalogItemDto>> SaveAsync(int companyId, int userId, int? id, CatalogItemWriteDto d, CancellationToken cancellationToken)
		{
			var savedId = 0;
			try
			{
				var failed = await StockTransactions.RunAsync<CatalogResult<CatalogItemDto>?>(mRepository, async () =>
				{
					await LockCompanyAsync(companyId, cancellationToken);
					Product row;
					BillingProductDetail? detail = null;
					List<PriceTier> tiers = [];
					if (id is { } existing)
					{
						// The 404 comes first, so another company's product never answers 409.
						var locked = await LockProductAsync(companyId, existing, cancellationToken);
						if (locked == null) return (CatalogResult<CatalogItemDto>.Fail(CatalogOutcome.ItemNotFound), false);
						row = locked;
						if (!SameVersion(d.Version, row.LatestUpdate)) return (CatalogResult<CatalogItemDto>.Fail(CatalogOutcome.ItemChanged), false);
						detail = await mRepository.GetQueryable<BillingProductDetail>(x => x.ProductId == existing).SingleOrDefaultAsync(cancellationToken);
						tiers = await mRepository.GetQueryable<PriceTier>(t => t.ProductId == existing).AsNoTracking().ToListAsync(cancellationToken);
					}
					else
					{
						if (!CatalogRules.IsNewCategory(d.CategoryId)) return (CatalogResult<CatalogItemDto>.Invalid(new() { ["CategoryId"] = ["Pick what kind of item it is."] }), false);
						row = new Product
						{
							SellerCompanyId = companyId, CategoryId = d.CategoryId, ServiceLevelId = ProductServiceLevel.Account, MaxLicenses = 1, IsActive = true,
							CreationDate = mTime.GetUtcNow().UtcDateTime,
						};
					}
					var category = row.CategoryId;
					var subscription = CatalogRules.IsSubscription(category);
					var hardware = category == ProductCategory.Hardware;
					// Tiers of another shape stay as they are; no tiers (a new item too) count as volume rows.
					var volumeRows = CatalogRules.VolumeRows(row.Price, tiers) != null;

					var errors = CatalogRules.Check(d, category, volumeRows);
					BillingCatalogSection? section = null;
					if (d.SectionId is { } sectionId)
					{
						section = await mRepository.GetQueryable<BillingCatalogSection>(s => s.Id == sectionId && s.SellerCompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
						if (section == null) errors.TryAdd("SectionId", ["Pick a section."]);
					}
					if (hardware && d.VendorCompanyId is { } vendorId && vendorId != row.VendorCompanyId && !await IsVisibleVendorAsync(companyId, userId, vendorId, cancellationToken))
						errors.TryAdd("VendorCompanyId", ["Choose a vendor from your Contacts, or leave it empty."]);
					var requiredId = hardware ? d.RequiredProductId : null;
					if (requiredId is { } planId && planId != detail?.RequiredProductId
						&& !await mRepository.GetQueryable<Product>(p => p.Id == planId && p.SellerCompanyId == companyId && p.IsActive
								&& (p.CategoryId == ProductCategory.Subscription || p.CategoryId == ProductCategory.Support)).AnyAsync(cancellationToken))
						errors.TryAdd("RequiredProductId", ["Choose an active subscription of your catalog."]);
					if (errors.Count > 0) return (CatalogResult<CatalogItemDto>.Invalid(errors), false);

					var before = ProductPriceHistory.Prices.Of(row.Price, detail?.PriceNotSet == true, tiers);
					var name = d.Name!.Trim();
					var part = CatalogRules.Clean(d.PartNumber);
					var own = id ?? 0;
					var others = from x in mRepository.GetQueryable<BillingProductDetail>(x => x.ProductId != own).AsNoTracking()
								 join p in mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId).AsNoTracking() on x.ProductId equals p.Id
								 select new { x.PartNumber, x.SectionId, p.Name };
					var otherRows = await others.ToListAsync(cancellationToken);
					var samePart = part == null ? [] : otherRows.Where(o => string.Equals(o.PartNumber, part, StringComparison.OrdinalIgnoreCase)).Select(o => o.Name).ToList();
					var sameName = otherRows.Any(o => o.SectionId == d.SectionId && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
					var warnings = CatalogRules.Warnings(d, category, samePart, sameName);

					row.Name = name;
					row.Description = CatalogRules.Clean(d.Description);
					row.Unit = d.Unit!.Trim();
					row.Price = d.PriceNotSet ? 0m : d.Price!.Value;
					if (hardware) row.VendorCompanyId = d.VendorCompanyId;
					if (id == null)
					{
						var taken = await mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId).AsNoTracking().Select(p => p.Sku).ToListAsync(cancellationToken);
						row.Sku = CatalogRules.Sku(part, section!.Name, taken.ToHashSet(StringComparer.OrdinalIgnoreCase));
						mRepository.Create(row);
						await mRepository.SaveAsync(cancellationToken);
					}
					else
					{
						// A change of the details or tiers alone must still move the product's LatestUpdate.
						mRepository.DbContext.Entry(row).Property(p => p.Name).IsModified = true;
					}

					if (detail == null)
					{
						detail = new BillingProductDetail { ProductId = row.Id };
						mRepository.Create(detail);
					}
					detail.SectionId = d.SectionId;
					detail.Group = CatalogRules.Clean(d.Group);
					detail.PartNumber = part;
					detail.Cost = d.Cost;
					detail.PriceNotSet = d.PriceNotSet;
					detail.Taxable = !subscription && d.Taxable;
					detail.DeliveryId = hardware ? d.DeliveryId : null;
					detail.SupplierPartNumber = hardware ? CatalogRules.Clean(d.SupplierPartNumber) : null;
					detail.RequiredProductId = requiredId;
					detail.StartDays = subscription ? d.StartDays!.Value : CatalogLimits.DefaultStartDays;
					detail.AgreementMonths = subscription ? d.AgreementMonths : null;
					// An existing note stays until it is ticked as checked.
					detail.CheckNote = d.ChecksOk ? null : detail.CheckNote ?? CatalogRules.Note(warnings);

					var after = tiers;
					if (volumeRows)
					{
						var wanted = (d.VolumePrices ?? []).OrderBy(r => r.FromQty).ToList();
						var wholesale = tiers.GroupBy(t => t.FromQty).ToDictionary(g => g.Key, g => g.First().WholesalePrice);
						after = wanted.Select((r, i) => new PriceTier
						{
							ProductId = row.Id, PricingUnitId = PricingUnit.Items, FromQty = r.FromQty, ToQty = i + 1 < wanted.Count ? wanted[i + 1].FromQty - 1 : null,
							// Never read for a price: kept on a row that stays, the retail price on a new one.
							WholesalePrice = wholesale.TryGetValue(r.FromQty, out var kept) ? kept : r.Price, RetailPrice = r.Price,
						}).ToList();
						await mRepository.GetQueryable<PriceTier>(t => t.ProductId == row.Id).ExecuteDeleteAsync(cancellationToken);
						foreach (var tier in after) mRepository.Create(tier);
					}
					if (id != null) ProductPriceHistory.Add(mRepository, row.Id, userId, mTime.GetUtcNow().UtcDateTime, before, ProductPriceHistory.Prices.Of(row.Price, d.PriceNotSet, after));
					await mRepository.SaveAsync(cancellationToken);
					savedId = row.Id;
					return (null, true);
				}, cancellationToken);
				if (failed != null) return failed;
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return CatalogResult<CatalogItemDto>.Fail(CatalogOutcome.ItemChanged);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && ProductRules.MapConstraint(pg) == BillingManagementOutcome.SkuTaken)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return CatalogResult<CatalogItemDto>.Fail(CatalogOutcome.SkuTaken);
			}
			return CatalogResult<CatalogItemDto>.Ok((await ItemsAsync(companyId, savedId, cancellationToken)).Single());
		}

		public async Task<CatalogResult<CatalogItemDto>> SetActiveAsync(int companyId, int id, CatalogActiveDto request, CancellationToken cancellationToken)
		{
			try
			{
				var outcome = await StockTransactions.RunAsync<CatalogOutcome>(mRepository, async () =>
				{
					var row = await LockProductAsync(companyId, id, cancellationToken);
					if (row == null) return (CatalogOutcome.ItemNotFound, false);
					if (!SameVersion(request.Version, row.LatestUpdate)) return (CatalogOutcome.ItemChanged, false);
					row.IsActive = request.IsActive;
					mRepository.DbContext.Entry(row).Property(p => p.IsActive).IsModified = true;
					await mRepository.SaveAsync(cancellationToken);
					return (CatalogOutcome.Done, true);
				}, cancellationToken);
				if (outcome != CatalogOutcome.Done) return CatalogResult<CatalogItemDto>.Fail(outcome);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return CatalogResult<CatalogItemDto>.Fail(CatalogOutcome.ItemChanged);
			}
			return CatalogResult<CatalogItemDto>.Ok((await ItemsAsync(companyId, id, cancellationToken)).Single());
		}

		public async Task<CatalogResult<List<CatalogSectionDto>>> SaveSectionsAsync(int companyId, CatalogSectionsSaveDto request, CancellationToken cancellationToken)
		{
			var rows = request.Sections ?? [];
			var removed = request.Removed ?? [];
			var errors = new Dictionary<string, string[]>();
			if (rows.Count > CatalogLimits.MaxSections) errors["Sections"] = [$"At most {CatalogLimits.MaxSections} sections."];
			for (var i = 0; i < rows.Count && errors.Count < 20; i++)
			{
				var name = CatalogRules.Clean(rows[i]?.Name);
				if (name == null) errors[$"Sections[{i}].Name"] = ["Every section needs a name."];
				else if (name.Length > CatalogLimits.SectionName) errors[$"Sections[{i}].Name"] = [$"At most {CatalogLimits.SectionName} characters."];
				if (rows[i]?.Description?.Trim().Length > CatalogLimits.SectionDescription) errors[$"Sections[{i}].Description"] = [$"At most {CatalogLimits.SectionDescription} characters."];
			}
			if (errors.Count > 0) return CatalogResult<List<CatalogSectionDto>>.Invalid(errors);
			try
			{
				var failed = await StockTransactions.RunAsync<CatalogResult<List<CatalogSectionDto>>?>(mRepository, async () =>
				{
					var changed = (CatalogResult<List<CatalogSectionDto>>.Fail(CatalogOutcome.SectionsChanged), false);
					await LockCompanyAsync(companyId, cancellationToken);
					var stored = await mRepository.GetQueryable<BillingCatalogSection>(s => s.SellerCompanyId == companyId).ToDictionaryAsync(s => s.Id, cancellationToken);
					// Every stored section is named exactly once, kept or removed, with the version it was loaded with.
					var named = rows.Where(r => r.Id != null).Select(r => (Id: r.Id!.Value, r.Version)).Concat(removed.Select(r => (r.Id, r.Version))).ToList();
					if (named.Count != stored.Count || named.Select(n => n.Id).Distinct().Count() != named.Count
						|| named.Any(n => !stored.TryGetValue(n.Id, out var s) || !SameVersion(n.Version, s.LatestUpdate))) return changed;
					var removedIds = removed.Select(r => r.Id).ToList();
					var used = removedIds.Count == 0 ? null
						: await mRepository.GetQueryable<BillingProductDetail>(x => x.SectionId != null && removedIds.Contains(x.SectionId.Value)).Select(x => x.SectionId).FirstOrDefaultAsync(cancellationToken);
					if (used is { } usedId) return (new CatalogResult<List<CatalogSectionDto>>(CatalogOutcome.SectionInUse, Section: stored[usedId].Name), false);
					// A code limited to a removed section must not lose the limit and so apply to everything.
					var namedByCode = removedIds.Count == 0 ? null
						: await (from x in mRepository.GetQueryable<BillingPromotionCodeSection>(x => removedIds.Contains(x.SectionId))
								 join c in mRepository.GetQueryable<BillingPromotionCode>() on x.PromotionCodeId equals c.Id
								 orderby c.Code
								 select new { x.SectionId, c.Code }).FirstOrDefaultAsync(cancellationToken);
					if (namedByCode != null) return (new CatalogResult<List<CatalogSectionDto>>(CatalogOutcome.SectionInUse, Section: stored[namedByCode.SectionId].Name, Code: namedByCode.Code), false);
					foreach (var removedId in removedIds) mRepository.DbContext.Remove(stored[removedId]);
					for (var i = 0; i < rows.Count; i++)
					{
						var section = rows[i].Id is { } sectionId ? stored[sectionId] : null;
						if (section == null)
						{
							section = new BillingCatalogSection { SellerCompanyId = companyId };
							mRepository.Create(section);
						}
						section.Name = rows[i].Name!.Trim();
						section.Description = CatalogRules.Clean(rows[i].Description);
						section.Position = i;
					}
					await mRepository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
				if (failed != null) return failed;
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return CatalogResult<List<CatalogSectionDto>>.Fail(CatalogOutcome.SectionsChanged);
			}
			return CatalogResult<List<CatalogSectionDto>>.Ok(await SectionsAsync(companyId, cancellationToken));
		}

		private async Task<List<CatalogSectionDto>> SectionsAsync(int companyId, CancellationToken cancellationToken)
		{
			var rows = await mRepository.GetQueryable<BillingCatalogSection>(s => s.SellerCompanyId == companyId).AsNoTracking().OrderBy(s => s.Position).ThenBy(s => s.Id).ToListAsync(cancellationToken);
			return rows.Select(s => new CatalogSectionDto { Id = s.Id, Name = s.Name, Description = s.Description, Version = ProductRules.Version(s.LatestUpdate) }).ToList();
		}

		/// <summary>The company's products (or the one) with details and tiers, by name. Three queries, none per row.</summary>
		private async Task<List<CatalogItemDto>> ItemsAsync(int companyId, int? id, CancellationToken cancellationToken)
		{
			var products = mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId).AsNoTracking();
			if (id is { } one) products = products.Where(p => p.Id == one);
			var rows = await (from p in products
							  join v in mRepository.GetQueryable<Company>().AsNoTracking() on p.VendorCompanyId equals v.Id into vendors
							  from v in vendors.DefaultIfEmpty()
							  orderby p.Name, p.Id
							  select new { Product = p, VendorName = v == null ? null : v.Name }).ToListAsync(cancellationToken);
			var details = await (from x in mRepository.GetQueryable<BillingProductDetail>().AsNoTracking()
								 join p in products on x.ProductId equals p.Id
								 select x).ToDictionaryAsync(x => x.ProductId, cancellationToken);
			var tiers = (await (from t in mRepository.GetQueryable<PriceTier>().AsNoTracking()
								join p in products on t.ProductId equals p.Id
								select t).ToListAsync(cancellationToken)).ToLookup(t => t.ProductId);
			return rows.Select(r =>
			{
				var p = r.Product;
				var d = details.GetValueOrDefault(p.Id);
				var own = tiers[p.Id].ToList();
				var volume = CatalogRules.VolumeRows(p.Price, own);
				return new CatalogItemDto
				{
					Id = p.Id, Sku = p.Sku, Name = p.Name, Description = p.Description, CategoryId = p.CategoryId, Unit = p.Unit, Price = p.Price, IsActive = p.IsActive,
					PriceNotSet = d?.PriceNotSet ?? false, VendorCompanyId = p.VendorCompanyId, VendorName = r.VendorName, SectionId = d?.SectionId, Group = d?.Group, PartNumber = d?.PartNumber,
					// Without details, today's documents tax every one-time line.
					Cost = d?.Cost, Taxable = d?.Taxable ?? !CatalogRules.IsSubscription(p.CategoryId), DeliveryId = d?.DeliveryId, SupplierPartNumber = d?.SupplierPartNumber,
					RequiredProductId = d?.RequiredProductId, StartDays = d?.StartDays ?? CatalogLimits.DefaultStartDays, AgreementMonths = d?.AgreementMonths, CheckNote = d?.CheckNote,
					VolumePrices = volume ?? [],
					OtherTiers = volume != null ? [] : own.OrderBy(t => t.PricingUnitId).ThenBy(t => t.FromQty)
						.Select(t => new ProductTierDto { PricingUnitId = t.PricingUnitId, FromQty = t.FromQty, ToQty = t.ToQty, WholesalePrice = t.WholesalePrice, RetailPrice = t.RetailPrice }).ToList(),
					Version = ProductRules.Version(p.LatestUpdate),
				};
			}).ToList();
		}

		private Task LockCompanyAsync(int companyId, CancellationToken cancellationToken) =>
			mRepository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);

		/// <summary>The company's product, its row locked until the transaction ends; null when there is none.</summary>
		private async Task<Product?> LockProductAsync(int companyId, int id, CancellationToken cancellationToken) =>
			(await mRepository.DbContext.Set<Product>().FromSql($"SELECT * FROM bill_product WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();

		private static bool SameVersion(string? version, DateTime latestUpdate) =>
			ProductRules.TryParseVersion(version, out var ticks) && DateTime.SpecifyKind(latestUpdate, DateTimeKind.Utc).Ticks == ticks;

		/// <summary>The same rule as on the Billing page: a Vendor-type contact company the caller can see.</summary>
		private async Task<bool> IsVisibleVendorAsync(int companyId, int userId, int vendorId, CancellationToken cancellationToken) =>
			await (from c in mRepository.GetQueryable<CompanyContact>(c => c.OwnerCompanyId == companyId && c.ContactCompanyId == vendorId && (c.OwnerUserId == null || c.OwnerUserId == userId)).AsNoTracking()
				   join i in mRepository.GetQueryable<CompanyInfo>(i => i.TypeId == CompanyType.Vendor).AsNoTracking() on c.ContactCompanyId equals i.CompanyId
				   select c).AnyAsync(cancellationToken);

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
