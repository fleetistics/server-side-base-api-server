using api_server.CompanyModules;
using api_server.CompanySettings;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.BillingManagement
{
	public interface IOrdersService
	{
		/// <summary>The rate about to be copied, today in the seller's zone, the zone and the two reference lists.</summary>
		Task<OrderSettingsDto> GetSettingsAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The seller's own book (accounts not suspended or archived) with the settings and the people of each. Empty for the public company.</summary>
		Task<OrderAccountListDto> FindAccountsAsync(int companyId, int userId, OrderAccountQuery query, CancellationToken cancellationToken);

		/// <summary>The seller's orders, newest first, with the summary. Empty for the public company.</summary>
		Task<OrderListDto> ListAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>OrderNotFound on failure (also another seller's order and the public company).</summary>
		Task<OrderResult<OrderDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken);

		/// <summary>NoCompany, InvalidBuyer, InvalidContact, InvalidProduct or Invalid on failure; a failure saves nothing and burns no number.</summary>
		Task<OrderResult<OrderWizardResultDto>> CreateWizardAsync(int companyId, int userId, OrderCreateDto request, CancellationToken cancellationToken);

		/// <summary>A Sent, unexpired quote becomes an Accepted quote with one Open order. NoCompany, QuoteNotFound or QuoteStatusChanged on failure.</summary>
		Task<QuoteResult<OrderDto>> ConvertAsync(int companyId, int userId, int quoteId, CancellationToken cancellationToken);

		/// <summary>The order of a signed sales quote, inside the caller's transaction, with the quote's figures, term, address and line descriptions. The quote row is locked by the caller.</summary>
		Task<BillingDocument> CreateFromSignedQuoteAsync(BillingDocument quote, BillingSalesQuote sales, int userId, DateOnly today, DateTime now, CancellationToken cancellationToken);

		/// <summary>Open to Completed. NoCompany, OrderNotFound or OrderStatusChanged on failure.</summary>
		Task<OrderResult<OrderDto>> CompleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken);

		/// <summary>Open to Cancelled with a reason. NoCompany, OrderNotFound or OrderStatusChanged on failure.</summary>
		Task<OrderResult<OrderDto>> CancelAsync(int companyId, int userId, int id, OrderCancelDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The orders of a seller company. An order is a document of type Order with its own copy of the quote's lines. Convert claims the quote with a guarded UPDATE (the row lock makes a parallel convert wait and then match
	/// nothing) and the unique SourceQuoteId index is the backstop. Complete and cancel are one guarded UPDATE. Nothing runs outside a request.
	/// </summary>
	public sealed class OrdersService : IOrdersService
	{
		public OrdersService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, IRecurringBillingService recurring, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mNumbers = numbers;
			mRecurring = recurring;
			mTime = time;
		}

		public async Task<OrderSettingsDto> GetSettingsAsync(int companyId, CancellationToken cancellationToken)
		{
			var (rate, isSet) = await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken);
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var methods = await mRepository.GetQueryable<BillingShippingMethod>().AsNoTracking().OrderBy(m => m.Id).Select(m => new OrderLookupItemDto { Id = m.Id, Name = m.Name }).ToListAsync(cancellationToken);
			var terms = await mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking().OrderBy(m => m.Id).Select(m => new OrderLookupItemDto { Id = m.Id, Name = m.Name }).ToListAsync(cancellationToken);
			var stock = (await StockOnHand.ReadAsync(mRepository, companyId, cancellationToken)).Select(s => new OrderStockDto { ProductId = s.Key, Quantity = s.Value }).ToList();
			var started = await InvoiceTaxes.StartedAsync(mRepository, companyId, cancellationToken);
			if (started) rate = 0m;
			return new OrderSettingsDto { TaxLater = started, Stock = stock, TaxRate = rate, TaxRateIsSet = isSet, Today = CompanyToday.In(zone, mTime.GetUtcNow(), out _), TimeZoneId = zone, ShippingMethods = methods, PaymentTerms = terms };
		}

		public async Task<OrderAccountListDto> FindAccountsAsync(int companyId, int userId, OrderAccountQuery query, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return new OrderAccountListDto { Items = [], HasMore = false };
			var term = OrderRules.Normalize(query.Search)?.ToLowerInvariant();
			var hasTerm = term != null;
			var locations = mRepository.GetQueryable<CompanyLocation>().AsNoTracking();
			// Query 1: the book joined to its companies; the city is the billing location's, else the first job site's (a correlated first-row subquery).
			var rows =
				from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId).AsNoTracking()
				join c in mRepository.GetQueryable<Company>(c => c.StatusId != CompanyStatus.Suspended && c.StatusId != CompanyStatus.Archived && c.Id != companyId && c.Id != CompanyConsts.PublicCompanyId).AsNoTracking() on a.CompanyId equals c.Id
				join i0 in mRepository.GetQueryable<CompanyInfo>().AsNoTracking() on c.Id equals i0.CompanyId into infos
				from i in infos.DefaultIfEmpty()
				select new
				{
					c.Id, c.Name, a.TaxExempt, a.DiscountPercent, a.PaymentTermId, a.PurchaseOrdersAllowed,
					Number = string.IsNullOrWhiteSpace(i!.AccountNumber) ? "ORG-" + c.Id.ToString().PadLeft(5, '0') : i.AccountNumber!,
					City = locations.Where(l => l.CompanyId == c.Id && (l.IsBilling || l.IsJobSite) && l.City != null && l.City != "").OrderByDescending(l => l.IsBilling).ThenBy(l => l.Id).Select(l => l.City).FirstOrDefault(),
					AnyCity = hasTerm && locations.Any(l => l.CompanyId == c.Id && l.City != null && l.City.ToLower().Contains(term!)),
				};
			if (hasTerm) rows = rows.Where(r => r.Name.ToLower().Contains(term!) || r.Number.ToLower().Contains(term!) || r.AnyCity);
			var found = await rows.OrderBy(r => r.Name).ThenBy(r => r.Id).Take(query.Limit + 1).ToListAsync(cancellationToken);
			var page = found.Take(query.Limit).ToList();

			// Query 2: the people of those companies in the seller's Contacts that the caller can see, Active.
			var ids = page.Select(r => r.Id).ToList();
			var people = ids.Count == 0 ? [] : await (
				from l in mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == companyId && l.ContactCompanyId != null && ids.Contains(l.ContactCompanyId.Value) && (l.OwnerUserId == null || l.OwnerUserId == userId)).AsNoTracking()
				join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on l.ContactUserId equals u.Id
				join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
				from i in infos.DefaultIfEmpty()
				select new { CompanyId = l.ContactCompanyId!.Value, u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email, u.Phone, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName, Mobile = i == null ? null : i.Mobile }
			).ToListAsync(cancellationToken);
			var byCompany = people.Select(p => new { p.CompanyId, Dto = new OrderContactDto { UserId = p.Id, Name = QuoteRules.PersonName(p.InfoFirst, p.InfoLast, p.DisplayName, p.FirstName, p.LastName, p.UserName), Email = p.Email, Phone = string.IsNullOrWhiteSpace(p.Mobile) ? p.Phone : p.Mobile } })
				.GroupBy(p => p.CompanyId).ToDictionary(g => g.Key, g => g.Select(p => p.Dto).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.UserId).Take(OrderLimits.AccountContactsMax).ToList());
			return new OrderAccountListDto
			{
				Items = page.Select(r => new OrderAccountDto
				{
					PurchaseOrdersAllowed = r.PurchaseOrdersAllowed,
					CompanyId = r.Id, Name = r.Name, AccountNumber = r.Number, City = r.City, TaxExempt = r.TaxExempt, DiscountPercent = r.DiscountPercent, PaymentTermId = r.PaymentTermId,
					Contacts = byCompany.GetValueOrDefault(r.Id) ?? [],
				}).ToList(),
				HasMore = found.Count > query.Limit,
			};
		}

		public async Task<OrderListDto> ListAsync(int companyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return new OrderListDto { Items = [], Summary = new OrderSummaryDto { OpenQuotes = 0, OpenOrders = 0, CompletedOrders = 0, RecurringAdded = 0 } };
			// Query 1: the orders with the buyer company, the source quote number and the contact (names composed in memory).
			var rows = await (from d in mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order).AsNoTracking()
							  join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
							  join q in mRepository.GetQueryable<BillingDocument>().AsNoTracking() on d.SourceQuoteId equals (int?)q.Id
							  join u in mRepository.GetQueryable<User>().AsNoTracking() on d.BuyerContactUserId equals (int?)u.Id
							  join i in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i.UserId into infos
							  from i in infos.DefaultIfEmpty()
							  orderby d.IssueDate descending, d.Id descending
							  select new
							  {
								  d.Id, d.Number, d.StatusId, d.BuyerCompanyId, CompanyName = c.Name, ContactId = u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName,
								  InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName, d.IssueDate, QuoteId = q.Id, QuoteNumber = q.Number, d.Total, d.RecurringMonthly,
								  LineCount = mRepository.GetQueryable<BillingDocumentLine>().Count(l => l.DocumentId == d.Id),
								  Units = mRepository.GetQueryable<BillingDocumentLine>().Where(l => l.DocumentId == d.Id).Sum(l => (decimal?)l.Quantity),
								  IsSigned = mRepository.GetQueryable<BillingQuoteSignature>().Any(x => x.DocumentId == q.Id),
							  }).ToListAsync(cancellationToken);
			// Query 2: the open quotes.
			var openQuotes = await mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform
				&& (d.StatusId == BillingDocumentStatus.Draft || d.StatusId == BillingDocumentStatus.Sent)).CountAsync(cancellationToken);
			// Query 3: the invoices of the orders that are not void.
			var invoices = (await mRepository.GetQueryable<BillingDocument>(x => x.SellerCompanyId == companyId && x.DocumentTypeId == BillingDocumentType.Invoice && x.SourceOrderId != null && x.StatusId != BillingDocumentStatus.Void)
				.AsNoTracking().Select(x => new { x.Id, x.Number, OrderId = x.SourceOrderId!.Value, x.IssuedAt, x.Total, x.PaidAmount }).ToListAsync(cancellationToken)).ToLookup(x => x.OrderId);
			return new OrderListDto
			{
				Items = rows.Select(r => new OrderListItemDto
				{
					Id = r.Id, Number = r.Number, StatusId = r.StatusId, BuyerCompanyId = r.BuyerCompanyId, BuyerCompanyName = r.CompanyName, BuyerContactUserId = r.ContactId,
					BuyerContactName = QuoteRules.PersonName(r.InfoFirst, r.InfoLast, r.DisplayName, r.FirstName, r.LastName, r.UserName), IssueDate = r.IssueDate,
					SourceQuoteId = r.QuoteId, SourceQuoteNumber = r.QuoteNumber, Total = r.Total, RecurringMonthly = r.RecurringMonthly,
					LineCount = r.LineCount, Units = r.Units ?? 0m, IsSigned = r.IsSigned,
					LatestInvoiceNumber = invoices[r.Id].OrderByDescending(x => x.Id).FirstOrDefault()?.Number,
					Payment = invoices[r.Id].Where(x => x.IssuedAt != null).OrderByDescending(x => x.Id).Select(x => x.PaidAmount >= x.Total ? "paid" : x.PaidAmount > 0 ? "partial" : "unpaid").FirstOrDefault(),
				}).ToList(),
				Summary = new OrderSummaryDto
				{
					OpenQuotes = openQuotes,
					OpenOrders = rows.Count(r => r.StatusId == BillingDocumentStatus.Open),
					CompletedOrders = rows.Count(r => r.StatusId == BillingDocumentStatus.Completed),
					RecurringAdded = rows.Where(r => r.StatusId == BillingDocumentStatus.Open || r.StatusId == BillingDocumentStatus.Completed).Sum(r => r.RecurringMonthly),
				},
			};
		}

		public async Task<OrderResult<OrderDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return OrderResult<OrderDto>.Fail(OrderOutcome.OrderNotFound);
			var dto = await ReadAsync(companyId, id, cancellationToken);
			return dto == null ? OrderResult<OrderDto>.Fail(OrderOutcome.OrderNotFound) : OrderResult<OrderDto>.Ok(dto);
		}

		private sealed record ProductRow(int Id, string Sku, string Name, string? Description, string Unit, decimal Price, bool IsActive, bool CategoryIsRecurring);

		public async Task<OrderResult<OrderWizardResultDto>> CreateWizardAsync(int companyId, int userId, OrderCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return OrderResult<OrderWizardResultDto>.Fail(OrderOutcome.NoCompany);
			// Everything that can fail is read before the transaction, so the counter locks are held only for the inserts. None of these reads locks a row.
			var today = await TodayAsync(companyId, cancellationToken);
			var account = await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId == request.BuyerCompanyId).AsNoTracking()
								 join c in mRepository.GetQueryable<Company>(c => c.StatusId != CompanyStatus.Suspended && c.StatusId != CompanyStatus.Archived && c.Id != companyId && c.Id != CompanyConsts.PublicCompanyId).AsNoTracking() on a.CompanyId equals c.Id
								 select new { a.TaxExempt, a.DiscountPercent, a.PaymentTermId, a.PurchaseOrdersAllowed }).FirstOrDefaultAsync(cancellationToken);
			if (account == null) return OrderResult<OrderWizardResultDto>.Fail(OrderOutcome.InvalidBuyer);
			var poNumber = OrderRules.Normalize(request.PurchaseOrderNumber);
			if (poNumber != null)
			{
				var why = !account.PurchaseOrdersAllowed ? "Purchase orders are not allowed for this account."
					: poNumber.Length > QuotePayMethod.PurchaseOrderNumber ? $"At most {QuotePayMethod.PurchaseOrderNumber} characters."
					: CardNumberRule.Holds(poNumber) ? CardNumberRule.Message : null;
				if (why != null) return OrderResult<OrderWizardResultDto>.Fail(OrderOutcome.Invalid, new Dictionary<string, string[]> { ["PurchaseOrderNumber"] = [why] });
			}
			var personOk = await (from l in mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == companyId && l.ContactUserId == request.BuyerContactUserId && l.ContactCompanyId == request.BuyerCompanyId
										&& (l.OwnerUserId == null || l.OwnerUserId == userId)).AsNoTracking()
								  join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on l.ContactUserId equals u.Id
								  select l.ContactUserId).AnyAsync(cancellationToken);
			if (!personOk) return OrderResult<OrderWizardResultDto>.Fail(OrderOutcome.InvalidContact);
			if (request.ShippingMethodId is { } methodId && !await mRepository.GetQueryable<BillingShippingMethod>(m => m.Id == methodId).AnyAsync(cancellationToken))
				return OrderResult<OrderWizardResultDto>.Fail(OrderOutcome.Invalid, new Dictionary<string, string[]> { ["ShippingMethodId"] = ["Choose a known shipping method."] });

			var lines = request.Lines!;
			var ids = lines.Select(l => l.ProductId).Distinct().ToList();
			var products = await (from p in mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId && ids.Contains(p.Id)).AsNoTracking()
								  join c in mRepository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
								  select new ProductRow(p.Id, p.Sku, p.Name, p.Description, p.Unit, p.Price, p.IsActive, c.IsRecurring)).ToDictionaryAsync(p => p.Id, cancellationToken);
			// Refused also with a price typed by hand.
			var unpriced = (await mRepository.GetQueryable<BillingProductDetail>(d => d.PriceNotSet && ids.Contains(d.ProductId)).AsNoTracking().Select(d => d.ProductId).ToListAsync(cancellationToken)).ToHashSet();
			var errors = new Dictionary<string, string[]>();
			for (var i = 0; i < lines.Count; i++)
				if (!products.TryGetValue(lines[i].ProductId, out var p) || !p.IsActive) errors[$"Lines[{i}].ProductId"] = ["Choose an active product of your catalog."];
				else if (unpriced.Contains(p.Id)) errors[$"Lines[{i}].ProductId"] = [CatalogRules.NoPriceYet];
			if (errors.Count > 0) return OrderResult<OrderWizardResultDto>.Fail(OrderOutcome.InvalidProduct, errors);
			var tierRows = await mRepository.GetQueryable<PriceTier>(t => ids.Contains(t.ProductId)).AsNoTracking().Select(t => new { t.ProductId, t.Id, t.PricingUnitId, t.FromQty, t.ToQty, t.RetailPrice }).ToListAsync(cancellationToken);
			var tiers = tierRows.GroupBy(t => t.ProductId).ToDictionary(g => g.Key, g => g.Select(t => new DocumentRules.TierInfo(t.Id, t.PricingUnitId, t.FromQty, t.ToQty, t.RetailPrice)).ToList());
			for (var i = 0; i < lines.Count; i++)
				if (!DocumentRules.UnitUsable(tiers.GetValueOrDefault(lines[i].ProductId) ?? [], lines[i].PricingUnitId)) errors[$"Lines[{i}].PricingUnitId"] = ["Choose a pricing unit that the product has tiers for."];
			if (errors.Count > 0) return OrderResult<OrderWizardResultDto>.Fail(OrderOutcome.Invalid, errors);

			// Plain data: per line the price (the user's override, else the tier rule), the copies and the amount; then the quote's totals and the order's.
			var prepared = lines.Select(l =>
			{
				var p = products[l.ProductId];
				var price = l.UnitPrice ?? DocumentRules.TierPrice(p.Price, tiers.GetValueOrDefault(l.ProductId) ?? [], l.Quantity, l.PricingUnitId);
				return new PreparedLine(p, l.Quantity, price, DocumentRules.LineAmount(l.Quantity, price), DocumentRules.IsRecurringLine(p.CategoryIsRecurring, p.Unit));
			}).ToList();
			var money = prepared.Select(l => new DocumentRules.MoneyLine(l.Amount, l.IsRecurring, l.Product.Unit)).ToList();
			var (taxRate, taxLater) = await InvoiceTaxes.QuoteRateAsync(mRepository, companyId, account.TaxExempt, cancellationToken);
			var shipping = request.ShippingCost ?? 0m;
			var quoteTotals = DocumentRules.Totals(money, 0m, 0m, taxRate);
			var orderTotals = DocumentRules.Totals(money, account.DiscountPercent, shipping, taxRate);
			var now = mTime.GetUtcNow().UtcDateTime;
			var shipTo = OrderRules.Normalize(request.ShipToAddress);
			var notes = OrderRules.Normalize(request.CustomerNotes);

			var db = mRepository.DbContext;
			var quoteId = 0; var quoteNumber = ""; var orderId = 0;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				// The block may run again (execution strategy): the failed transaction, counter increments included, is rolled back, so it takes the same numbers.
				db.ChangeTracker.Clear();
				orderId = 0;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				quoteNumber = await mNumbers.NextAsync(companyId, BillingDocumentType.Quote, today.Year, cancellationToken);
				var quote = new BillingDocument
				{
					SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Quote, ContextId = BillingDocumentContext.Platform, Number = quoteNumber,
					StatusId = request.AsDraft ? BillingDocumentStatus.Draft : BillingDocumentStatus.Accepted, BuyerCompanyId = request.BuyerCompanyId, BuyerContactUserId = request.BuyerContactUserId,
					IssueDate = today, ExpiryDate = today.AddDays(30), TaxRate = taxRate, TaxLater = taxLater, Subtotal = quoteTotals.Subtotal, TaxAmount = quoteTotals.TaxAmount, Total = quoteTotals.Total, RecurringMonthly = quoteTotals.RecurringMonthly,
					CustomerNote = notes, CreatedByUserId = userId, CreationDate = now, Lines = NewLines(prepared), PurchaseOrderNumber = poNumber,
				};
				mRepository.Create(quote);
				await mRepository.SaveAsync(cancellationToken);
				if (!request.AsDraft)
				{
					var order = NewOrder(companyId, userId, now, today, await mNumbers.NextAsync(companyId, BillingDocumentType.Order, today.Year, cancellationToken), quote.Id,
						request.BuyerCompanyId, request.BuyerContactUserId, notes, null, taxRate, account.DiscountPercent, account.PaymentTermId, request.ShippingMethodId, shipping, shipTo, orderTotals, NewLines(prepared));
					order.PurchaseOrderNumber = poNumber;
					order.TaxLater = taxLater;
					mRepository.Create(order);
					await mRepository.SaveAsync(cancellationToken);
					await ServiceOrders.LinkAsync(mRepository, order, userId, now, cancellationToken);
					orderId = order.Id;
				}
				await transaction.CommitAsync(cancellationToken);
				quoteId = quote.Id;
			});
			db.ChangeTracker.Clear();
			return OrderResult<OrderWizardResultDto>.Ok(new OrderWizardResultDto
			{
				QuoteId = quoteId, QuoteNumber = quoteNumber, QuoteStatusId = request.AsDraft ? BillingDocumentStatus.Draft : BillingDocumentStatus.Accepted,
				Order = orderId == 0 ? null : await ReadAsync(companyId, orderId, cancellationToken),
			});
		}

		public async Task<QuoteResult<OrderDto>> ConvertAsync(int companyId, int userId, int quoteId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return QuoteResult<OrderDto>.Fail(QuoteOutcome.NoCompany);
			// Reads without a lock: the zone, the quote header (404, then the fast status check) and the buyer's book row.
			var today = await TodayAsync(companyId, cancellationToken);
			var quote = await mRepository.GetQueryable<BillingDocument>(d => d.Id == quoteId && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform).AsNoTracking()
				.Select(d => new { d.StatusId, d.ExpiryDate, d.BuyerCompanyId, d.BuyerContactUserId, d.TaxRate, d.TaxLater, d.CustomerNote, d.InternalNote, d.PurchaseOrderNumber }).FirstOrDefaultAsync(cancellationToken);
			if (quote == null) return QuoteResult<OrderDto>.Fail(QuoteOutcome.QuoteNotFound);
			if (await SalesMarks.IsSalesQuoteAsync(mRepository, quoteId, cancellationToken)) return QuoteResult<OrderDto>.Fail(QuoteOutcome.ManagedInQuotesOrders);
			if (quote.StatusId != BillingDocumentStatus.Sent || quote.ExpiryDate < today) return QuoteResult<OrderDto>.Fail(QuoteOutcome.QuoteStatusChanged);
			// A buyer that is not in the book (item 13 allows any Contacts company) gets the defaults: not exempt, 0 %, Net 30.
			var account = await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId == quote.BuyerCompanyId).AsNoTracking()
				.Select(a => new { a.TaxExempt, a.DiscountPercent, a.PaymentTermId }).FirstOrDefaultAsync(cancellationToken);
			var exempt = account?.TaxExempt ?? false;
			var discountPercent = account?.DiscountPercent ?? 0m;
			var termId = account?.PaymentTermId ?? BillingPaymentTerm.Net30;
			var taxRate = exempt ? 0m : quote.TaxRate;
			var now = mTime.GetUtcNow().UtcDateTime;

			var db = mRepository.DbContext;
			var claimed = true;
			var orderId = 0;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					claimed = true; orderId = 0;
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The claim: one guarded UPDATE locks the quote row. A parallel convert waits here, re-checks the committed row, matches nothing and answers 409.
					var rows = await mRepository.GetQueryable<BillingDocument>(d => d.Id == quoteId && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform
							&& d.StatusId == BillingDocumentStatus.Sent && d.ExpiryDate >= today)
						.ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, BillingDocumentStatus.Accepted), cancellationToken);
					if (rows != 1) { claimed = false; return; }
					// The row is locked and a Sent quote cannot change, so the lines read now are the ones converted.
					var quoteLines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == quoteId).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
					var money = quoteLines.Select(l => new DocumentRules.MoneyLine(l.LineAmount, l.IsRecurring, l.Unit)).ToList();
					var totals = DocumentRules.Totals(money, discountPercent, 0m, taxRate);
					var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Order, today.Year, cancellationToken);
					var order = NewOrder(companyId, userId, now, today, number, quoteId, quote.BuyerCompanyId, quote.BuyerContactUserId!.Value, quote.CustomerNote, quote.InternalNote, taxRate, discountPercent, termId, null, 0m, null, totals,
						quoteLines.Select(Copy).ToList());
					order.PurchaseOrderNumber = quote.PurchaseOrderNumber;
					order.TaxLater = quote.TaxLater;
					mRepository.Create(order);
					try { await mRepository.SaveAsync(cancellationToken); }
					catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && OrderRules.MapConstraint(pg) is not null)
					{
						// The unique index on the source quote decided it. Leaving the block without a commit rolls the claim back too.
						db.ChangeTracker.Clear();
						claimed = false;
						return;
					}
					await ServiceOrders.LinkAsync(mRepository, order, userId, now, cancellationToken);
					await transaction.CommitAsync(cancellationToken);
					orderId = order.Id;
				});
			}
			finally { db.ChangeTracker.Clear(); }
			if (!claimed) return QuoteResult<OrderDto>.Fail(QuoteOutcome.QuoteStatusChanged);
			return QuoteResult<OrderDto>.Ok((await ReadAsync(companyId, orderId, cancellationToken))!);
		}

		public async Task<BillingDocument> CreateFromSignedQuoteAsync(BillingDocument quote, BillingSalesQuote sales, int userId, DateOnly today, DateTime now, CancellationToken cancellationToken)
		{
			var quoteLines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == quote.Id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			// The figures the customer signed: no discount beside the line prices, no shipping.
			var totals = new DocumentRules.DocumentTotals(quote.Subtotal, 0m, quote.TaxAmount, quote.Total, quote.RecurringMonthly);
			var number = await mNumbers.NextAsync(quote.SellerCompanyId, BillingDocumentType.Order, today.Year, cancellationToken);
			var order = NewOrder(quote.SellerCompanyId, userId, now, today, number, quote.Id, quote.BuyerCompanyId, quote.BuyerContactUserId!.Value, quote.CustomerNote, quote.InternalNote, quote.TaxRate, 0m,
				sales.PaymentTermId, null, 0m, sales.ShipToAddress, totals, quoteLines.Select(Copy).ToList());
			order.TaxLater = quote.TaxLater;
			mRepository.Create(order);
			await mRepository.SaveAsync(cancellationToken);
			var ids = quoteLines.Select(l => l.Id).ToList();
			var priced = await mRepository.GetQueryable<BillingSalesLine>(s => ids.Contains(s.LineId)).AsNoTracking().ToDictionaryAsync(s => s.LineId, cancellationToken);
			foreach (var line in quoteLines)
			{
				if (!priced.TryGetValue(line.Id, out var from)) continue;
				mRepository.Create(new BillingSalesLine
				{
					LineId = order.Lines.Single(l => l.Position == line.Position).Id, CategoryId = from.CategoryId, SectionId = from.SectionId, SectionName = from.SectionName, Group = from.Group, PartNumber = from.PartNumber,
					Taxable = from.Taxable, DeliveryId = from.DeliveryId, RequiredProductId = from.RequiredProductId, StartDays = from.StartDays, ListPrice = from.ListPrice, TierFromQty = from.TierFromQty,
					IsManualPrice = from.IsManualPrice, Reduction = from.Reduction,
				});
			}
			await mRepository.SaveAsync(cancellationToken);
			await ServiceOrders.LinkAsync(mRepository, order, userId, now, cancellationToken);
			return order;
		}

		private static BillingDocumentLine Copy(BillingDocumentLine l) => new()
		{
			Position = l.Position, ProductId = l.ProductId, Sku = l.Sku, Name = l.Name, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.LineAmount, IsRecurring = l.IsRecurring,
		};

		public async Task<OrderResult<OrderDto>> CompleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return OrderResult<OrderDto>.Fail(OrderOutcome.NoCompany);
			if (!await ExistsAsync(companyId, id, cancellationToken)) return OrderResult<OrderDto>.Fail(OrderOutcome.OrderNotFound);
			if (await SalesMarks.IsSalesOrderAsync(mRepository, companyId, id, cancellationToken)) return OrderResult<OrderDto>.Fail(OrderOutcome.ManagedInQuotesOrders);
			var now = mTime.GetUtcNow().UtcDateTime;
			var today = await TodayAsync(companyId, cancellationToken);
			var db = mRepository.DbContext;
			var completed = false;
			// Item 15: the guarded UPDATE and the recurring charges of the order are one transaction. A complete racing a cancel has one winner, and charges exist only for the winner.
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				completed = false;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var rows = await mRepository.GetQueryable<BillingDocument>(d => d.Id == id && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order && d.StatusId == BillingDocumentStatus.Open)
					.ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, BillingDocumentStatus.Completed).SetProperty(d => d.ClosedAt, now).SetProperty(d => d.ClosedByUserId, userId), cancellationToken);
				if (rows != 1) return;
				await mRecurring.CreateChargesAsync(companyId, id, DocumentRules.FirstOfMonth(today), cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				completed = true;
			});
			db.ChangeTracker.Clear();
			return completed ? OrderResult<OrderDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!) : OrderResult<OrderDto>.Fail(OrderOutcome.OrderStatusChanged);
		}

		public async Task<OrderResult<OrderDto>> CancelAsync(int companyId, int userId, int id, OrderCancelDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return OrderResult<OrderDto>.Fail(OrderOutcome.NoCompany);
			if (!await ExistsAsync(companyId, id, cancellationToken)) return OrderResult<OrderDto>.Fail(OrderOutcome.OrderNotFound);
			if (await SalesMarks.IsSalesOrderAsync(mRepository, companyId, id, cancellationToken)) return OrderResult<OrderDto>.Fail(OrderOutcome.ManagedInQuotesOrders);
			var now = mTime.GetUtcNow().UtcDateTime;
			var reason = OrderRules.Normalize(request.Reason)!;
			var db = mRepository.DbContext;
			var outcome = OrderOutcome.Done;
			// Item 15 (D8): the order row is locked (SELECT ... FOR UPDATE, same style as create invoice from order), so a parallel invoice create waits for our commit or is seen here.
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				outcome = OrderOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var orderType = BillingDocumentType.Order;
				var locked = await db.Set<BillingDocument>().FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {orderType} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
				if (locked.Count == 0) { outcome = OrderOutcome.OrderNotFound; return; }
				if (locked[0].StatusId != BillingDocumentStatus.Open) { outcome = OrderOutcome.OrderStatusChanged; return; }
				if (await mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.SourceOrderId == id && d.StatusId != BillingDocumentStatus.Void).AnyAsync(cancellationToken)) { outcome = OrderOutcome.OrderInvoiced; return; }
				await mRepository.GetQueryable<BillingDocument>(d => d.Id == id && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order && d.StatusId == BillingDocumentStatus.Open)
					.ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, BillingDocumentStatus.Cancelled).SetProperty(d => d.ClosedAt, now).SetProperty(d => d.ClosedByUserId, userId).SetProperty(d => d.CancelReason, reason), cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return outcome == OrderOutcome.Done ? OrderResult<OrderDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!) : OrderResult<OrderDto>.Fail(outcome);
		}

		private async Task<bool> ExistsAsync(int companyId, int id, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<BillingDocument>(d => d.Id == id && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order).AnyAsync(cancellationToken);

		private sealed record PreparedLine(ProductRow Product, int Quantity, decimal UnitPrice, decimal Amount, bool IsRecurring);

		private static List<BillingDocumentLine> NewLines(List<PreparedLine> lines) => lines.Select((l, i) => new BillingDocumentLine
		{
			Position = i + 1, ProductId = l.Product.Id, Sku = l.Product.Sku, Name = l.Product.Name, Description = OrderRules.Normalize(l.Product.Description), Unit = l.Product.Unit,
			Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.Amount, IsRecurring = l.IsRecurring,
		}).ToList();

		private static BillingDocument NewOrder(int companyId, int userId, DateTime now, DateOnly today, string number, int sourceQuoteId, int buyerCompanyId, int buyerContactUserId, string? customerNote, string? internalNote,
			decimal taxRate, decimal discountPercent, short paymentTermId, short? shippingMethodId, decimal shippingCost, string? shipTo, DocumentRules.DocumentTotals totals, List<BillingDocumentLine> lines) => new()
		{
			SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Order, ContextId = BillingDocumentContext.Platform, Number = number, StatusId = BillingDocumentStatus.Open,
			BuyerCompanyId = buyerCompanyId, BuyerContactUserId = buyerContactUserId, IssueDate = today, ExpiryDate = null, TaxRate = taxRate,
			Subtotal = totals.Subtotal, TaxAmount = totals.TaxAmount, Total = totals.Total, RecurringMonthly = totals.RecurringMonthly,
			CustomerNote = customerNote, InternalNote = internalNote, CreatedByUserId = userId, CreationDate = now,
			SourceQuoteId = sourceQuoteId, DiscountPercent = discountPercent, DiscountAmount = totals.DiscountAmount, ShippingMethodId = shippingMethodId, ShippingCost = shippingCost, ShipToAddress = shipTo, PaymentTermId = paymentTermId,
			Lines = lines,
		};

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);

		/// <summary>Two queries: the header with every name, the lines by position. Null when there is no such order of this seller.</summary>
		private async Task<OrderDto?> ReadAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var h = await (from d in mRepository.GetQueryable<BillingDocument>(d => d.Id == id && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order).AsNoTracking()
						   join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
						   join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
						   join q in mRepository.GetQueryable<BillingDocument>().AsNoTracking() on d.SourceQuoteId equals (int?)q.Id
						   join inv0 in mRepository.GetQueryable<BillingDocument>(x => x.DocumentTypeId == BillingDocumentType.Invoice).AsNoTracking() on (int?)d.Id equals inv0.SourceOrderId into invoices
						   from inv in invoices.DefaultIfEmpty()
						   join u in mRepository.GetQueryable<User>().AsNoTracking() on d.BuyerContactUserId equals (int?)u.Id
						   join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
						   from i in infos.DefaultIfEmpty()
						   join t in mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking() on d.PaymentTermId equals (short?)t.Id
						   join m0 in mRepository.GetQueryable<BillingShippingMethod>().AsNoTracking() on d.ShippingMethodId equals (short?)m0.Id into methods
						   from m in methods.DefaultIfEmpty()
						   join cu0 in mRepository.GetQueryable<User>().AsNoTracking() on d.ClosedByUserId equals (int?)cu0.Id into closers
						   from cu in closers.DefaultIfEmpty()
						   join ci0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on d.ClosedByUserId equals (int?)ci0.UserId into closerInfos
						   from ci in closerInfos.DefaultIfEmpty()
						   select new
						   {
							   Doc = d, SellerName = s.Name, BuyerName = c.Name, QuoteNumber = q.Number, InvoiceId = inv == null ? (int?)null : inv.Id, InvoiceNumber = inv == null ? null : inv.Number, ContactId = u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email,
							   InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName, TermName = t.Name, MethodName = m == null ? null : m.Name,
							   CloserFound = cu != null, CloserDisplay = cu == null ? null : cu.DisplayName, CloserFirst = cu == null ? null : cu.FirstName, CloserLast = cu == null ? null : cu.LastName, CloserUserName = cu == null ? null : cu.UserName,
							   CloserInfoFirst = ci == null ? null : ci.FirstName, CloserInfoLast = ci == null ? null : ci.LastName,
						   }).SingleOrDefaultAsync(cancellationToken);
			if (h == null) return null;
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var d0 = h.Doc;
			var signature = await mRepository.GetQueryable<BillingQuoteSignature>(x => x.DocumentId == d0.SourceQuoteId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var signed = signature == null ? null : SalesContent.Read<SalesSignedCopy>(signature.Content);
			var writer = await SalesMarks.IsSalesQuoteAsync(mRepository, d0.SourceQuoteId!.Value, cancellationToken)
				? await mRepository.GetQueryable<BillingDocument>(x => x.Id == d0.SourceQuoteId && x.SellerCompanyId == companyId).AsNoTracking().Select(x => x.CreatedByUserId).FirstOrDefaultAsync(cancellationToken)
				: d0.CreatedByUserId;
			var person = await (from u in mRepository.GetQueryable<User>(u => u.Id == writer).AsNoTracking()
								join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
								from i in infos.DefaultIfEmpty()
								select new { u.DisplayName, u.FirstName, u.LastName, u.UserName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).FirstOrDefaultAsync(cancellationToken);
			var preparedBy = person == null ? null : QuoteRules.PersonName(person.InfoFirst, person.InfoLast, person.DisplayName, person.FirstName, person.LastName, person.UserName);
			var invoice = await mRepository.GetQueryable<BillingDocument>(x => x.SellerCompanyId == companyId && x.DocumentTypeId == BillingDocumentType.Invoice && x.SourceOrderId == id && x.StatusId != BillingDocumentStatus.Void)
				.AsNoTracking().OrderByDescending(x => x.Id).Select(x => new { x.Number, x.IssuedAt, x.Total, x.PaidAmount }).FirstOrDefaultAsync(cancellationToken);
			var payment = invoice?.IssuedAt == null ? null : invoice.PaidAmount >= invoice.Total ? "paid" : invoice.PaidAmount > 0 ? "partial" : "unpaid";
			return new OrderDto
			{
				PurchaseOrderNumber = d0.PurchaseOrderNumber, PreferredPaymentMethod = signature?.PaymentMethodId is { } chosen ? QuotePayments.Name(chosen) : null,
				PreparedByName = preparedBy, SignedByName = signature?.SignerName, SignedAt = signature == null ? null : DateTime.SpecifyKind(signature.SignedAt, DateTimeKind.Utc),
				TermsTitle = signed?.Quote.TermsTitle, TermsVersion = signed?.Quote.TermsVersion, IsSigned = signature != null, Payment = payment, LatestInvoiceNumber = invoice?.Number,
				LineCount = lines.Count, Units = lines.Sum(l => l.Quantity),
				Id = d0.Id, Number = d0.Number, StatusId = d0.StatusId, BuyerCompanyId = d0.BuyerCompanyId, BuyerCompanyName = h.BuyerName, BuyerContactUserId = h.ContactId,
				BuyerContactName = QuoteRules.PersonName(h.InfoFirst, h.InfoLast, h.DisplayName, h.FirstName, h.LastName, h.UserName), IssueDate = d0.IssueDate,
				SourceQuoteId = d0.SourceQuoteId!.Value, SourceQuoteNumber = h.QuoteNumber, Total = d0.Total, RecurringMonthly = d0.RecurringMonthly,
				SellerName = h.SellerName, BuyerContactEmail = h.Email, TaxLater = d0.TaxLater, TaxRate = d0.TaxRate, Subtotal = d0.Subtotal, DiscountPercent = d0.DiscountPercent!.Value, DiscountAmount = d0.DiscountAmount!.Value,
				ShippingMethodId = d0.ShippingMethodId, ShippingMethodName = h.MethodName, ShippingCost = d0.ShippingCost!.Value, ShipToAddress = d0.ShipToAddress, TaxAmount = d0.TaxAmount,
				PaymentTermId = d0.PaymentTermId!.Value, PaymentTermName = h.TermName, CustomerNotes = d0.CustomerNote, InternalNotes = d0.InternalNote,
				InvoiceId = h.InvoiceId, InvoiceNumber = h.InvoiceNumber,
				ClosedAt = d0.ClosedAt, ClosedByName = h.CloserFound ? QuoteRules.PersonName(h.CloserInfoFirst, h.CloserInfoLast, h.CloserDisplay, h.CloserFirst, h.CloserLast, h.CloserUserName) : null, CancelReason = d0.CancelReason,
				Lines = lines.Select(l => new QuoteLineDto
				{
					Id = l.Id, ProductId = l.ProductId, Sku = l.Sku, Name = l.Name, Description = l.Description, Unit = l.Unit,
					Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.LineAmount, IsRecurring = l.IsRecurring,
				}).ToList(),
			};
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly IDocumentNumberService mNumbers;
		private readonly IRecurringBillingService mRecurring;
		private readonly TimeProvider mTime;
	}
}
