using api_server.Inventory;
using api_server.Notifications;
using api_server.CompanySettings;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IQuotesService
	{
		/// <summary>The rate about to be copied, today in the seller's zone, and the zone.</summary>
		Task<QuoteSettingsDto> GetSettingsAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The seller's quotes, newest first, without lines. Empty for the public company.</summary>
		Task<List<QuoteListItemDto>> ListAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>QuoteNotFound on failure (also another seller's quote and the public company).</summary>
		Task<QuoteResult<QuoteDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken);

		/// <summary>NoCompany, InvalidBuyer or InvalidProduct on failure.</summary>
		Task<QuoteResult<QuoteDto>> CreateAsync(int companyId, int userId, QuoteCreateDto request, CancellationToken cancellationToken);

		/// <summary>NoCompany, QuoteNotFound, QuoteStatusChanged, QuoteChanged, Invalid, InvalidBuyer or InvalidProduct on failure.</summary>
		Task<QuoteResult<QuoteDto>> UpdateAsync(int companyId, int userId, int id, QuotePutDto request, CancellationToken cancellationToken);

		/// <summary>Draft to Sent. NoCompany, QuoteNotFound, QuoteStatusChanged or QuoteChanged on failure.</summary>
		Task<QuoteResult<QuoteDto>> SendAsync(int companyId, int userId, int id, QuoteVersionDto request, CancellationToken cancellationToken);

		/// <summary>Sent to Declined (also after its expiry date). NoCompany, QuoteNotFound or QuoteStatusChanged on failure.</summary>
		Task<QuoteResult<QuoteDto>> DeclineAsync(int companyId, int id, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The quotes of a seller company. Create and update run in one transaction with the execution strategy; the number is taken inside it.
	/// A draft edit replaces the lines as a whole and keeps the number and the copied tax rate. Nothing runs outside a request.
	/// </summary>
	public sealed class QuotesService : IQuotesService
	{
		public QuotesService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mNumbers = numbers;
			mTime = time;
		}

		public async Task<QuoteSettingsDto> GetSettingsAsync(int companyId, CancellationToken cancellationToken)
		{
			var (rate, isSet) = await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken);
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var started = await InvoiceTaxes.StartedAsync(mRepository, companyId, cancellationToken);
			if (started) rate = 0m;
			return new QuoteSettingsDto { TaxLater = started, TaxRate = rate, TaxRateIsSet = isSet || started, Today = CompanyToday.In(zone, mTime.GetUtcNow(), out _), TimeZoneId = zone };
		}

		public async Task<List<QuoteListItemDto>> ListAsync(int companyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return [];
			var today = await TodayAsync(companyId, cancellationToken);
			// One query: the quotes with the buyer company and contact (names composed in memory).
			var rows = await (from d in mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform).AsNoTracking()
							  join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
							  join u in mRepository.GetQueryable<User>().AsNoTracking() on d.BuyerContactUserId equals (int?)u.Id
							  join i in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i.UserId into infos
							  from i in infos.DefaultIfEmpty()
							  join o0 in mRepository.GetQueryable<BillingDocument>(o => o.DocumentTypeId == BillingDocumentType.Order).AsNoTracking() on (int?)d.Id equals o0.SourceQuoteId into orders
							  from o in orders.DefaultIfEmpty()
							  orderby d.IssueDate descending, d.Id descending
							  select new
							  {
								  d.Id, d.Number, d.StatusId, d.BuyerCompanyId, CompanyName = c.Name, ContactId = u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email,
								  InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName, d.IssueDate, d.ExpiryDate, d.Total,
								  LineCount = mRepository.GetQueryable<BillingDocumentLine>().Count(l => l.DocumentId == d.Id),
								  Units = mRepository.GetQueryable<BillingDocumentLine>().Where(l => l.DocumentId == d.Id).Sum(l => (decimal?)l.Quantity),
								  IsSigned = mRepository.GetQueryable<BillingQuoteSignature>().Any(x => x.DocumentId == d.Id),
								  d.RecurringMonthly, d.IsCustomerRequest, OrderId = o == null ? (int?)null : o.Id, OrderNumber = o == null ? null : o.Number,
							  }).ToListAsync(cancellationToken);
			return rows.Select(r => new QuoteListItemDto
			{
				Id = r.Id, Number = r.Number, StatusId = r.StatusId, IsExpired = DocumentRules.IsExpired(r.StatusId, r.ExpiryDate, today),
				BuyerCompanyId = r.BuyerCompanyId, BuyerCompanyName = r.CompanyName, BuyerContactUserId = r.ContactId,
				BuyerContactName = QuoteRules.PersonName(r.InfoFirst, r.InfoLast, r.DisplayName, r.FirstName, r.LastName, r.UserName), BuyerContactEmail = r.Email,
				IssueDate = r.IssueDate, ExpiryDate = r.ExpiryDate!.Value, Total = r.Total,
				RecurringMonthly = r.RecurringMonthly, IsCustomerRequest = r.IsCustomerRequest, OrderId = r.OrderId, OrderNumber = r.OrderNumber,
				LineCount = r.LineCount, Units = r.Units ?? 0m, IsSigned = r.IsSigned,
			}).ToList();
		}

		public async Task<QuoteResult<QuoteDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteNotFound);
			var dto = await ReadAsync(companyId, id, cancellationToken);
			return dto == null ? QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteNotFound) : QuoteResult<QuoteDto>.Ok(dto);
		}

		public async Task<QuoteResult<QuoteDto>> CreateAsync(int companyId, int userId, QuoteCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.NoCompany);
			// Everything that can fail is read before the transaction, so the counter lock is held only for the insert.
			var buyerCompanyId = await FindBuyerCompanyAsync(companyId, userId, request.BuyerContactUserId, cancellationToken);
			if (buyerCompanyId == null) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.InvalidBuyer);
			// An exempt buyer account copies a rate of 0 (item 14). A buyer that is not in the book is not exempt.
			var (rate, taxLater) = await InvoiceTaxes.QuoteRateAsync(mRepository, companyId, await IsExemptAsync(companyId, buyerCompanyId.Value, cancellationToken), cancellationToken);
			var lines = request.Lines!;
			var products = await FindProductsAsync(companyId, lines, cancellationToken);
			var errors = new Dictionary<string, string[]>();
			for (var i = 0; i < lines.Count; i++) CheckProduct(products, lines[i].ProductId, i, errors);
			if (errors.Count > 0) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.InvalidProduct, errors);

			var copies = lines.Select(l => products[l.ProductId]).ToList();
			var amounts = lines.Select(l => DocumentRules.LineAmount(l.Quantity, l.UnitPrice)).ToList();
			var recurring = copies.Select(c => c.IsRecurring).ToList();
			var totals = DocumentRules.Totals(amounts.Select((a, i) => new DocumentRules.MoneyLine(a, recurring[i], copies[i].Unit)).ToList(), 0m, 0m, rate);
			var now = mTime.GetUtcNow().UtcDateTime;
			var issue = request.IssueDate!.Value;
			var db = mRepository.DbContext;
			var savedId = 0;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				// The block may run again (execution strategy): the failed transaction, counter increment included, is rolled back, so it takes the same number.
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Quote, issue.Year, cancellationToken);
				var doc = new BillingDocument
				{
					SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Quote, ContextId = BillingDocumentContext.Platform, Number = number,
					StatusId = request.Send ? BillingDocumentStatus.Sent : BillingDocumentStatus.Draft, BuyerCompanyId = buyerCompanyId.Value, BuyerContactUserId = request.BuyerContactUserId,
					IssueDate = issue, ExpiryDate = request.ExpiryDate, TaxRate = rate, TaxLater = taxLater, Subtotal = totals.Subtotal, TaxAmount = totals.TaxAmount, Total = totals.Total, RecurringMonthly = totals.RecurringMonthly,
					CustomerNote = QuoteRules.Normalize(request.CustomerNotes), InternalNote = QuoteRules.Normalize(request.InternalNotes), CreatedByUserId = userId, CreationDate = now,
					Lines = lines.Select((l, i) => NewLine(i, l, copies[i].Sku, copies[i].Name, copies[i].Unit, amounts[i], recurring[i])).ToList(),
				};
				mRepository.Create(doc);
				await mRepository.SaveAsync(cancellationToken);
				if (request.Send) await TellSentAsync(doc, userId, cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				savedId = doc.Id;
			});
			db.ChangeTracker.Clear();
			return QuoteResult<QuoteDto>.Ok((await ReadAsync(companyId, savedId, cancellationToken))!);
		}

		public async Task<QuoteResult<QuoteDto>> UpdateAsync(int companyId, int userId, int id, QuotePutDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.NoCompany);
			var db = mRepository.DbContext;
			var failure = QuoteOutcome.Done;
			IReadOnlyDictionary<string, string[]>? failureErrors = null;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					failure = QuoteOutcome.Done;
					failureErrors = null;
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The 404 comes first, so another seller's quote never answers 409; then status, then version.
					// The row is locked (FOR UPDATE): a parallel edit waits for the winner's commit, then fails the status or version check.
					var quoteType = BillingDocumentType.Quote;
					var platform = BillingDocumentContext.Platform;
					var doc = (await db.Set<BillingDocument>().FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {quoteType} AND \"ContextId\" = {platform} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
					if (doc == null) { failure = QuoteOutcome.QuoteNotFound; return; }
					if (await SalesMarks.IsSalesQuoteAsync(mRepository, id, cancellationToken)) { failure = QuoteOutcome.ManagedInQuotesOrders; return; }
					if (doc.StatusId != BillingDocumentStatus.Draft) { failure = QuoteOutcome.QuoteStatusChanged; return; }
					if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) { failure = QuoteOutcome.QuoteChanged; return; }

					var body = request.Lines!;
					// The old lines are read before they are deleted: a line that continues an old one with the same product keeps its copies.
					var oldLines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().ToDictionaryAsync(l => l.Id, cancellationToken);
					var lineErrors = new Dictionary<string, string[]>();
					for (var i = 0; i < body.Count; i++)
						if (body[i].LineId is { } lineId && !oldLines.ContainsKey(lineId)) lineErrors[$"Lines[{i}].LineId"] = ["That line is not a line of this quote."];
					if (lineErrors.Count > 0) { failure = QuoteOutcome.Invalid; failureErrors = lineErrors; return; }

					if (request.BuyerContactUserId != doc.BuyerContactUserId)
					{
						var buyerCompanyId = await FindBuyerCompanyAsync(companyId, userId, request.BuyerContactUserId, cancellationToken);
						if (buyerCompanyId == null) { failure = QuoteOutcome.InvalidBuyer; return; }
						doc.BuyerContactUserId = request.BuyerContactUserId;
						// A new buyer company copies the rate again: 0 when its account is exempt, else the seller's current rate. An edit that keeps the company keeps the rate.
						if (buyerCompanyId.Value != doc.BuyerCompanyId)
						{
							(doc.TaxRate, doc.TaxLater) = await InvoiceTaxes.QuoteRateAsync(mRepository, companyId, await IsExemptAsync(companyId, buyerCompanyId.Value, cancellationToken), cancellationToken);
							doc.BuyerCompanyId = buyerCompanyId.Value;
						}
					}

					// A new line, or a line whose product changed, is checked and copied fresh.
					var kept = body.Select(l => l.LineId is { } lid && oldLines[lid].ProductId == l.ProductId ? oldLines[lid] : null).ToList();
					var fresh = body.Where((l, i) => kept[i] == null).ToList();
					var products = await FindProductsAsync(companyId, fresh, cancellationToken);
					var errors = new Dictionary<string, string[]>();
					for (var i = 0; i < body.Count; i++) if (kept[i] == null) CheckProduct(products, body[i].ProductId, i, errors);
					if (errors.Count > 0) { failure = QuoteOutcome.InvalidProduct; failureErrors = errors; return; }

					var amounts = body.Select(l => DocumentRules.LineAmount(l.Quantity, l.UnitPrice)).ToList();
					// A continuing line keeps its stored flag and unit; a new or changed one takes them from its product.
					var recurring = body.Select((l, i) => kept[i]?.IsRecurring ?? products[l.ProductId].IsRecurring).ToList();
					var units = body.Select((l, i) => kept[i]?.Unit ?? products[l.ProductId].Unit).ToList();
					var totals = DocumentRules.Totals(amounts.Select((a, i) => new DocumentRules.MoneyLine(a, recurring[i], units[i])).ToList(), 0m, 0m, doc.TaxRate);
					doc.StatusId = request.Send ? BillingDocumentStatus.Sent : BillingDocumentStatus.Draft;
					doc.IssueDate = request.IssueDate!.Value;
					doc.ExpiryDate = request.ExpiryDate;
					doc.Subtotal = totals.Subtotal; doc.TaxAmount = totals.TaxAmount; doc.Total = totals.Total; doc.RecurringMonthly = totals.RecurringMonthly;
					doc.CustomerNote = QuoteRules.Normalize(request.CustomerNotes);
					doc.InternalNote = QuoteRules.Normalize(request.InternalNotes);
					// A change of the lines alone must still update the document row, so its LatestUpdate (the trigger) moves.
					db.Entry(doc).Property(d => d.Total).IsModified = true;
					// The position index is not deferrable, so the old lines go first (set-based), then the new ones are added.
					await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).ExecuteDeleteAsync(cancellationToken);
					for (var i = 0; i < body.Count; i++)
					{
						var copy = kept[i] ?? null;
						var product = copy == null ? products[body[i].ProductId] : null;
						mRepository.Create(NewLine(i, body[i], copy?.Sku ?? product!.Sku, copy?.Name ?? product!.Name, copy?.Unit ?? product!.Unit, amounts[i], recurring[i], id));
					}
					await mRepository.SaveAsync(cancellationToken);
					if (request.Send) await TellSentAsync(doc, userId, cancellationToken);
					await transaction.CommitAsync(cancellationToken);
				});
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteChanged);
			}
			db.ChangeTracker.Clear();
			if (failure != QuoteOutcome.Done) return QuoteResult<QuoteDto>.Fail(failure, failureErrors);
			return QuoteResult<QuoteDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		private async Task TellSentAsync(BillingDocument quote, int userId, CancellationToken cancellationToken) =>
			await PageNotices.TellAsync(mRepository, NoticePage.BuyerQuotes, quote.BuyerCompanyId, userId, $"Quote {quote.Number} received",
				[$"From {await PageNotices.CompanyAsync(mRepository, quote.SellerCompanyId, cancellationToken)}", PageNotices.Total(quote.Total)], NoticePage.BuyerQuotes.Record("quote", quote.Id),
				mTime.GetUtcNow().UtcDateTime, cancellationToken);

		public async Task<QuoteResult<QuoteDto>> SendAsync(int companyId, int userId, int id, QuoteVersionDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.NoCompany);
			var db = mRepository.DbContext;
			db.ChangeTracker.Clear();
			var doc = await mRepository.GetQueryable<BillingDocument>(d => d.Id == id && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform).SingleOrDefaultAsync(cancellationToken);
			if (doc == null) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteNotFound);
			if (await SalesMarks.IsSalesQuoteAsync(mRepository, id, cancellationToken)) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.ManagedInQuotesOrders);
			if (doc.StatusId != BillingDocumentStatus.Draft) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteStatusChanged);
			if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteChanged);
			// The status and the buyer's notice go together. The row version of the update refuses a quote changed since the read above.
			try
			{
				await StockTransactions.RunAsync<bool>(mRepository, async () =>
				{
					db.Attach(doc);
					doc.StatusId = BillingDocumentStatus.Sent;
					db.Entry(doc).Property(d => d.StatusId).IsModified = true;
					await mRepository.SaveAsync(cancellationToken);
					await TellSentAsync(doc, userId, cancellationToken);
					return (true, true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteChanged); }
			db.ChangeTracker.Clear();
			return QuoteResult<QuoteDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		public async Task<QuoteResult<QuoteDto>> DeclineAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.NoCompany);
			var db = mRepository.DbContext;
			db.ChangeTracker.Clear();
			var doc = await mRepository.GetQueryable<BillingDocument>(d => d.Id == id && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform).SingleOrDefaultAsync(cancellationToken);
			if (doc == null) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteNotFound);
			if (await SalesMarks.IsSalesQuoteAsync(mRepository, id, cancellationToken)) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.ManagedInQuotesOrders);
			if (doc.StatusId != BillingDocumentStatus.Sent) return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteStatusChanged);
			doc.StatusId = BillingDocumentStatus.Declined;
			try { await mRepository.SaveAsync(cancellationToken); }
			// The status is the only thing that can have moved under a decline.
			catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return QuoteResult<QuoteDto>.Fail(QuoteOutcome.QuoteStatusChanged); }
			db.ChangeTracker.Clear();
			return QuoteResult<QuoteDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		private static BillingDocumentLine NewLine(int index, QuoteLineInDto l, string sku, string name, string unit, decimal amount, bool isRecurring, int documentId = 0) => new()
		{
			DocumentId = documentId, Position = index + 1, ProductId = l.ProductId, Sku = sku, Name = name, Description = QuoteRules.Normalize(l.Description), Unit = unit,
			Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = amount, IsRecurring = isRecurring,
		};

		private sealed record ProductCopy(int Id, string Sku, string Name, string Unit, bool IsActive, bool IsRecurring, bool PriceNotSet);

		/// <summary>One query for the seller's products of the given lines.</summary>
		private async Task<Dictionary<int, ProductCopy>> FindProductsAsync(int companyId, List<QuoteLineInDto> lines, CancellationToken cancellationToken)
		{
			var ids = lines.Select(l => l.ProductId).Distinct().ToList();
			if (ids.Count == 0) return [];
			// One query: the category joins in for the recurring flag.
			var unpriced = mRepository.GetQueryable<BillingProductDetail>(d => d.PriceNotSet);
			return await (from p in mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId && ids.Contains(p.Id)).AsNoTracking()
						  join c in mRepository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
						  select new ProductCopy(p.Id, p.Sku, p.Name, p.Unit, p.IsActive, DocumentRules.IsRecurringLine(c.IsRecurring, p.Unit), unpriced.Any(d => d.ProductId == p.Id))).ToDictionaryAsync(p => p.Id, cancellationToken);
		}

		private static void CheckProduct(Dictionary<int, ProductCopy> products, int productId, int index, Dictionary<string, string[]> errors)
		{
			if (!products.TryGetValue(productId, out var p) || !p.IsActive) errors[$"Lines[{index}].ProductId"] = ["Choose an active product of your catalog."];
			else if (p.PriceNotSet) errors[$"Lines[{index}].ProductId"] = [CatalogRules.NoPriceYet];
		}

		/// <summary>
		/// One query: the buyer company of a contact person the caller can see (company-wide, or private to the caller), who is Active, with a company that is neither the seller nor
		/// the public company, and that company is one of the seller's accounts or a Contacts company the caller can see. Null = not available.
		/// </summary>
		private async Task<int?> FindBuyerCompanyAsync(int sellerId, int userId, int contactUserId, CancellationToken cancellationToken)
		{
			var accounts = mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == sellerId).AsNoTracking();
			var contacts = mRepository.GetQueryable<CompanyContact>(c => c.OwnerCompanyId == sellerId && (c.OwnerUserId == null || c.OwnerUserId == userId)).AsNoTracking();
			return await (from l in mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == sellerId && l.ContactUserId == contactUserId && (l.OwnerUserId == null || l.OwnerUserId == userId)
					&& l.ContactCompanyId != null && l.ContactCompanyId != sellerId && l.ContactCompanyId != CompanyConsts.PublicCompanyId).AsNoTracking()
				   join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on l.ContactUserId equals u.Id
				   where accounts.Any(a => a.CompanyId == l.ContactCompanyId) || contacts.Any(c => c.ContactCompanyId == l.ContactCompanyId)
				   select l.ContactCompanyId).FirstOrDefaultAsync(cancellationToken);
		}

		/// <summary>True when the buyer company has a row in the seller's account book with TaxExempt. A buyer that is not in the book is not exempt.</summary>
		private async Task<bool> IsExemptAsync(int sellerId, int buyerCompanyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == sellerId && a.CompanyId == buyerCompanyId && a.TaxExempt).AsNoTracking().AnyAsync(cancellationToken);

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);

		/// <summary>Three queries: the zone, the header with seller and buyer names, the lines by position. Null when there is no such quote of this seller.</summary>
		private async Task<QuoteDto?> ReadAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var h = await (from d in mRepository.GetQueryable<BillingDocument>(d => d.Id == id && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform).AsNoTracking()
						   join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
						   join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
						   join u in mRepository.GetQueryable<User>().AsNoTracking() on d.BuyerContactUserId equals (int?)u.Id
						   join i in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i.UserId into infos
						   from i in infos.DefaultIfEmpty()
						   join o0 in mRepository.GetQueryable<BillingDocument>(o => o.DocumentTypeId == BillingDocumentType.Order).AsNoTracking() on (int?)d.Id equals o0.SourceQuoteId into orders
						   from o in orders.DefaultIfEmpty()
						   select new
						   {
							   OrderId = o == null ? (int?)null : o.Id, OrderNumber = o == null ? null : o.Number, Doc = d, SellerName = s.Name, BuyerName = c.Name, ContactId = u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email,
							   InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName,
						   }).SingleOrDefaultAsync(cancellationToken);
			if (h == null) return null;
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var d0 = h.Doc;
			return new QuoteDto
			{
				Id = d0.Id, Number = d0.Number, StatusId = d0.StatusId, IsExpired = DocumentRules.IsExpired(d0.StatusId, d0.ExpiryDate, today),
				BuyerCompanyId = d0.BuyerCompanyId, BuyerCompanyName = h.BuyerName, BuyerContactUserId = h.ContactId,
				BuyerContactName = QuoteRules.PersonName(h.InfoFirst, h.InfoLast, h.DisplayName, h.FirstName, h.LastName, h.UserName), BuyerContactEmail = h.Email,
				IssueDate = d0.IssueDate, ExpiryDate = d0.ExpiryDate!.Value, Total = d0.Total,
				RecurringMonthly = d0.RecurringMonthly, IsCustomerRequest = d0.IsCustomerRequest, OrderId = h.OrderId, OrderNumber = h.OrderNumber,
				SellerName = h.SellerName, TaxLater = d0.TaxLater, TaxRate = d0.TaxRate, Subtotal = d0.Subtotal, TaxAmount = d0.TaxAmount, CustomerNotes = d0.CustomerNote, InternalNotes = d0.InternalNote,
				Version = DocumentRules.VersionOf(d0.LatestUpdate),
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
		private readonly TimeProvider mTime;
	}
}
