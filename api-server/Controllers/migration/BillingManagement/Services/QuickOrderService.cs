using api_server.CompanySettings;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IQuickOrderService
	{
		/// <summary>The seller, the retail catalog and the caller's contact details. NotAnAccount on failure.</summary>
		Task<OrderResult<QuickOrderContextDto>> GetContextAsync(int callerCompanyId, int userId, int? sellerCompanyId, CancellationToken cancellationToken);

		/// <summary>One draft quote in the seller's books. NotAnAccount, InvalidProduct, Invalid or QuickOrderLimit on failure.</summary>
		Task<OrderResult<QuickOrderResultDto>> SubmitAsync(int callerCompanyId, int userId, QuickOrderCreateDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Quick Order: a buyer company in a seller's book asks for one product. Callers are buyers, so nothing here reads the seller scope of the token: the seller comes from the caller's own book rows.
	/// The only effect is one draft quote in the seller's books, flagged as a customer request. A suspended or archived caller company counts as in no book.
	/// </summary>
	public sealed class QuickOrderService : IQuickOrderService
	{
		public QuickOrderService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mNumbers = numbers;
			mTime = time;
		}

		private sealed record Book(int SellerCompanyId, string SellerName, bool TaxExempt);

		/// <summary>The books the caller's company is in, oldest first (one query). Empty when the company is suspended, archived or the public company.</summary>
		private async Task<List<Book>> BooksAsync(int callerCompanyId, CancellationToken cancellationToken) =>
			await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.CompanyId == callerCompanyId).AsNoTracking()
				   join b in mRepository.GetQueryable<Company>(b => b.Id == callerCompanyId && b.Id != CompanyConsts.PublicCompanyId && b.StatusId != CompanyStatus.Suspended && b.StatusId != CompanyStatus.Archived).AsNoTracking() on a.CompanyId equals b.Id
				   join s in mRepository.GetQueryable<Company>().AsNoTracking() on a.OwnerCompanyId equals s.Id
				   orderby a.Id
				   select new Book(s.Id, s.Name, a.TaxExempt)).ToListAsync(cancellationToken);

		public async Task<OrderResult<QuickOrderContextDto>> GetContextAsync(int callerCompanyId, int userId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var books = await BooksAsync(callerCompanyId, cancellationToken);
			var book = sellerCompanyId == null ? books.FirstOrDefault() : books.FirstOrDefault(b => b.SellerCompanyId == sellerCompanyId);
			if (book == null) return OrderResult<QuickOrderContextDto>.Fail(OrderOutcome.NotAnAccount);

			var unpriced = mRepository.GetQueryable<BillingProductDetail>(d => d.PriceNotSet);
			var rows = await (from p in mRepository.GetQueryable<Product>(p => p.SellerCompanyId == book.SellerCompanyId && p.IsActive).AsNoTracking()
							  join c in mRepository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
							  where !unpriced.Any(d => d.ProductId == p.Id)
							  orderby p.Sku
							  select new { p.Id, p.Sku, p.Name, p.Description, p.CategoryId, p.Unit, p.Price, c.IsRecurring }).ToListAsync(cancellationToken);
			var ids = rows.Select(r => r.Id).ToList();
			var tierRows = ids.Count == 0 ? [] : await mRepository.GetQueryable<PriceTier>(t => ids.Contains(t.ProductId)).AsNoTracking().OrderBy(t => t.PricingUnitId).ThenBy(t => t.FromQty)
				.Select(t => new { t.ProductId, t.PricingUnitId, t.FromQty, t.ToQty, t.RetailPrice }).ToListAsync(cancellationToken);
			var tiers = tierRows.GroupBy(t => t.ProductId).ToDictionary(g => g.Key, g => g.Select(t => new QuickOrderTierDto { PricingUnitId = t.PricingUnitId, FromQty = t.FromQty, ToQty = t.ToQty, Price = t.RetailPrice }).ToList());
			var categories = await mRepository.GetQueryable<ProductCategory>().AsNoTracking().OrderBy(c => c.Id).Select(c => new OrderLookupItemDto { Id = c.Id, Name = c.Name }).ToListAsync(cancellationToken);
			var units = await mRepository.GetQueryable<PricingUnit>().AsNoTracking().OrderBy(u => u.Id).Select(u => new OrderLookupItemDto { Id = u.Id, Name = u.Name }).ToListAsync(cancellationToken);
			var me = await (from u in mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking()
							join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
							from i in infos.DefaultIfEmpty()
							select new { u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email, u.Phone, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName, Mobile = i == null ? null : i.Mobile }).FirstOrDefaultAsync(cancellationToken);
			return OrderResult<QuickOrderContextDto>.Ok(new QuickOrderContextDto
			{
				SellerCompanyId = book.SellerCompanyId, SellerName = book.SellerName,
				Sellers = books.Select(b => new QuickOrderSellerDto { CompanyId = b.SellerCompanyId, Name = b.SellerName }).ToList(),
				Contact = new QuickOrderContactDto
				{
					Name = me == null ? "" : QuoteRules.PersonName(me.InfoFirst, me.InfoLast, me.DisplayName, me.FirstName, me.LastName, me.UserName), Email = me?.Email,
					Phone = me == null ? null : string.IsNullOrWhiteSpace(me.Mobile) ? me.Phone : me.Mobile,
				},
				Categories = categories, PricingUnits = units,
				Products = rows.Select(r => new QuickOrderProductDto
				{
					Id = r.Id, Sku = r.Sku, Name = r.Name, Description = r.Description, CategoryId = r.CategoryId, Unit = r.Unit, Price = r.Price, IsRecurring = DocumentRules.IsRecurringLine(r.IsRecurring, r.Unit),
					Tiers = tiers.GetValueOrDefault(r.Id) ?? [],
				}).ToList(),
			});
		}

		public async Task<OrderResult<QuickOrderResultDto>> SubmitAsync(int callerCompanyId, int userId, QuickOrderCreateDto request, CancellationToken cancellationToken)
		{
			var books = await BooksAsync(callerCompanyId, cancellationToken);
			var book = request.SellerCompanyId == null ? books.FirstOrDefault() : books.FirstOrDefault(b => b.SellerCompanyId == request.SellerCompanyId);
			if (book == null) return OrderResult<QuickOrderResultDto>.Fail(OrderOutcome.NotAnAccount);
			var sellerId = book.SellerCompanyId;

			var unpriced = mRepository.GetQueryable<BillingProductDetail>(d => d.PriceNotSet);
			var product = await (from p in mRepository.GetQueryable<Product>(p => p.SellerCompanyId == sellerId && p.Id == request.ProductId && p.IsActive).AsNoTracking()
								 join c in mRepository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
								 where !unpriced.Any(d => d.ProductId == p.Id)
								 select new { p.Id, p.Sku, p.Name, p.Description, p.Unit, p.Price, c.IsRecurring }).FirstOrDefaultAsync(cancellationToken);
			if (product == null) return OrderResult<QuickOrderResultDto>.Fail(OrderOutcome.InvalidProduct, new Dictionary<string, string[]> { ["ProductId"] = ["Choose an active product of this seller."] });
			var tiers = await mRepository.GetQueryable<PriceTier>(t => t.ProductId == product.Id).AsNoTracking().Select(t => new { t.Id, t.PricingUnitId, t.FromQty, t.ToQty, t.RetailPrice }).ToListAsync(cancellationToken);
			var tierInfos = tiers.Select(t => new DocumentRules.TierInfo(t.Id, t.PricingUnitId, t.FromQty, t.ToQty, t.RetailPrice)).ToList();
			if (!DocumentRules.UnitUsable(tierInfos, request.PricingUnitId))
				return OrderResult<QuickOrderResultDto>.Fail(OrderOutcome.Invalid, new Dictionary<string, string[]> { ["PricingUnitId"] = ["Choose a pricing unit that the product has tiers for."] });
			var (rate, _) = await BillingTaxReader.ReadAsync(mRepository, sellerId, cancellationToken);
			var zone = await mSettings.GetTimeZoneIdAsync(sellerId, cancellationToken);
			var now = mTime.GetUtcNow();
			var today = CompanyToday.In(zone, now, out _);
			var taxRate = book.TaxExempt ? 0m : rate;
			var price = DocumentRules.TierPrice(product.Price, tierInfos, request.Quantity, request.PricingUnitId);
			var amount = DocumentRules.LineAmount(request.Quantity, price);
			var recurring = DocumentRules.IsRecurringLine(product.IsRecurring, product.Unit);
			var totals = DocumentRules.Totals([new DocumentRules.MoneyLine(amount, recurring, product.Unit)], 0m, 0m, taxRate);
			var note = OrderRules.CustomerRequestNote(OrderRules.Normalize(request.ContactName)!, OrderRules.Normalize(request.ContactEmail)!, OrderRules.Normalize(request.ContactPhone),
				OrderRules.Normalize(request.Location), OrderRules.Normalize(request.Notes));

			var db = mRepository.DbContext;
			var quoteNumber = "";
			var overLimit = false;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				overLimit = false;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var number = await mNumbers.NextAsync(sellerId, BillingDocumentType.Quote, today.Year, cancellationToken);
				// Item 15 (D4): the cap is counted after the number is taken. The Quote counter row of this seller is locked until commit, so the requests queue here and each counts the committed ones: the cap of 20 is exact.
				if (await mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == sellerId && d.DocumentTypeId == BillingDocumentType.Quote && d.IsCustomerRequest
					&& d.StatusId == BillingDocumentStatus.Draft && d.BuyerCompanyId == callerCompanyId).CountAsync(cancellationToken) >= OrderLimits.QuickOpenRequests) { overLimit = true; return; }
				mRepository.Create(new BillingDocument
				{
					SellerCompanyId = sellerId, DocumentTypeId = BillingDocumentType.Quote, ContextId = BillingDocumentContext.Platform, Number = number, StatusId = BillingDocumentStatus.Draft,
					BuyerCompanyId = callerCompanyId, BuyerContactUserId = userId, IssueDate = today, ExpiryDate = today.AddDays(30), TaxRate = taxRate,
					Subtotal = totals.Subtotal, TaxAmount = totals.TaxAmount, Total = totals.Total, RecurringMonthly = totals.RecurringMonthly, IsCustomerRequest = true,
					CustomerNote = note, CreatedByUserId = userId, CreationDate = now.UtcDateTime,
					Lines =
					[
						new BillingDocumentLine
						{
							Position = 1, ProductId = product.Id, Sku = product.Sku, Name = product.Name, Description = OrderRules.Normalize(product.Description), Unit = product.Unit,
							Quantity = request.Quantity, UnitPrice = price, LineAmount = amount, IsRecurring = recurring,
						},
					],
				});
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				quoteNumber = number;
			});
			db.ChangeTracker.Clear();
			if (overLimit) return OrderResult<QuickOrderResultDto>.Fail(OrderOutcome.QuickOrderLimit);
			return OrderResult<QuickOrderResultDto>.Ok(new QuickOrderResultDto { QuoteNumber = quoteNumber, SellerName = book.SellerName });
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly IDocumentNumberService mNumbers;
		private readonly TimeProvider mTime;
	}
}
