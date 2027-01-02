using api_server.Notifications;
using db_model.CompanySettings;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_service.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface ISalesQuotesService
	{
		Task<SalesListDto> ListAsync(int companyId, CancellationToken cancellationToken);
		Task<SalesResult<SalesDetailDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken);
		Task<SalesAccountListDto> AccountsAsync(int companyId, int userId, string? search, int limit, CancellationToken cancellationToken);
		Task<SalesResult<SalesPreviewResultDto>> PreviewAsync(int companyId, int userId, SalesPreviewDto request, CancellationToken cancellationToken);
		Task<SalesResult<SalesDetailDto>> CreateAsync(int companyId, int userId, SalesQuoteWriteDto request, CancellationToken cancellationToken);
		Task<SalesResult<SalesDetailDto>> UpdateAsync(int companyId, int userId, int id, SalesQuotePutDto request, CancellationToken cancellationToken);
		Task<SalesResult<SalesSentDto>> SendAsync(int companyId, int userId, int id, SalesSendDto request, string? portalUrl, CancellationToken cancellationToken);
		Task<SalesResult<SalesSentDto>> ReviseAsync(int companyId, int userId, int id, SalesReviseDto request, string? portalUrl, CancellationToken cancellationToken);
		Task<SalesResult<SalesDetailDto>> WithdrawAsync(int companyId, int userId, int id, SalesReasonDto request, CancellationToken cancellationToken);
		/// <summary>One more email about a sent quote that is still open, at most one a day.</summary>
		Task<SalesResult<SalesReminderDto>> RemindAsync(int companyId, int userId, int id, string? portalUrl, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The quotes a company makes on Quotes &amp; Orders. A sales quote is a normal <c>bill_document</c> quote with a <c>bill_sales_quote</c> row. Every query filters by the company as the seller.
	/// Lock order of the writes: the quote row, the code row, the credit rows in Id order, the checks, the number counter.
	/// </summary>
	public sealed class SalesQuotesService : ISalesQuotesService
	{
		public SalesQuotesService(IRepository repository, ISalesQuotePricer pricer, IDiscountRuleService discounts, IDocumentNumberService numbers, ICompanySettingsService settings, INotificationSender sender,
			TimeProvider time, ILogger<SalesQuotesService> logger)
		{
			mRepository = repository;
			mPricer = pricer;
			mDiscounts = discounts;
			mNumbers = numbers;
			mSettings = settings;
			mSender = sender;
			mTime = time;
			mLogger = logger;
		}

		// ---------------------------------------------------------------- reads

		public async Task<SalesListDto> ListAsync(int companyId, CancellationToken cancellationToken)
		{
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, mTime.GetUtcNow(), out _);
			var rows = await (from d in Quotes(companyId).AsNoTracking()
							  join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
							  join ci0 in mRepository.GetQueryable<CompanyInfo>().AsNoTracking() on d.BuyerCompanyId equals ci0.CompanyId into companyInfos
							  from ci in companyInfos.DefaultIfEmpty()
							  join s0 in mRepository.GetQueryable<BillingSalesQuote>().AsNoTracking() on d.Id equals s0.DocumentId into sales
							  from s in sales.DefaultIfEmpty()
							  join o0 in mRepository.GetQueryable<BillingDocument>(o => o.SellerCompanyId == companyId && o.DocumentTypeId == BillingDocumentType.Order).AsNoTracking() on (int?)d.Id equals o0.SourceQuoteId into orders
							  from o in orders.DefaultIfEmpty()
							  join u0 in mRepository.GetQueryable<User>().AsNoTracking() on d.BuyerContactUserId equals (int?)u0.Id into users
							  from u in users.DefaultIfEmpty()
							  orderby d.CreationDate descending, d.Id descending
							  select new
							  {
								  d.Id, d.Number, d.StatusId, d.BuyerCompanyId, AccountName = c.Name, AccountNumber = ci == null ? null : ci.AccountNumber, d.BuyerContactUserId, Email = u == null ? null : u.Email,
								  d.IssueDate, d.ExpiryDate, d.Total, d.RecurringMonthly, d.CreatedByUserId,
								  IsSales = s != null, Withdrawn = s != null && s.IsWithdrawn, Credit = s == null ? 0m : s.CreditAmount, TermId = s == null ? (short?)null : s.PaymentTermId,
								  OrderId = o == null ? (int?)null : o.Id, OrderNumber = o == null ? null : o.Number, OrderStatus = o == null ? (short?)null : o.StatusId, OrderTerm = o == null ? null : o.PaymentTermId,
							  }).ToListAsync(cancellationToken);
			var names = await NamesAsync(rows.SelectMany(r => new[] { r.BuyerContactUserId, r.CreatedByUserId }), cancellationToken);
			var terms = await mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking().OrderBy(t => t.Id).Select(t => new SalesPaymentTermDto { Id = t.Id, Name = t.Name }).ToListAsync(cancellationToken);
			var quoteIds = rows.Select(r => r.Id).ToList();
			var reminded = await mRepository.GetQueryable<BillingQuoteReminder>(m => m.SellerCompanyId == companyId && quoteIds.Contains(m.QuoteId)).AsNoTracking()
				.GroupBy(m => m.QuoteId).Select(g => new { QuoteId = g.Key, At = g.Max(m => m.SentAt) }).ToDictionaryAsync(g => g.QuoteId, g => g.At, cancellationToken);
			var items = rows.Select(r => new SalesRowDto
			{
				Id = r.Id, Number = r.Number, IsSalesQuote = r.IsSales, State = SalesStates.Of(r.StatusId, r.Withdrawn, r.OrderStatus), IsExpired = DocumentRules.IsExpired(r.StatusId, r.ExpiryDate, today),
				BuyerCompanyId = r.BuyerCompanyId, AccountName = r.AccountName, AccountNumber = AccountNumber(r.BuyerCompanyId, r.AccountNumber),
				ContactName = names.GetValueOrDefault(r.BuyerContactUserId ?? 0) ?? "", ContactEmail = r.Email, IssueDate = r.IssueDate, ExpiryDate = r.ExpiryDate ?? r.IssueDate,
				Due = r.Total - r.Credit, RecurringMonthly = r.RecurringMonthly, PaymentTerm = terms.FirstOrDefault(t => t.Id == (r.TermId ?? r.OrderTerm))?.Name,
				CreatedByName = names.GetValueOrDefault(r.CreatedByUserId) ?? "", OrderId = r.OrderId, OrderNumber = r.OrderNumber,
				RemindedAt = reminded.TryGetValue(r.Id, out var at) ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null,
			}).ToList();
			var (rate, rateIsSet) = await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken);
			var started = await InvoiceTaxes.StartedAsync(mRepository, companyId, cancellationToken);
			var sent = items.Where(i => i.State == SalesStates.Sent).ToList();
			return new SalesListDto
			{
				Items = items, Today = today, TimeZoneId = zone, TaxLater = started, TaxRate = started ? 0m : rate, TaxRateIsSet = rateIsSet, PaymentTerms = terms,
				Figures = new SalesFiguresDto
				{
					Awaiting = sent.Count, AwaitingOneTime = sent.Sum(i => i.Due), Fulfilling = items.Count(i => i.State == SalesStates.Fulfilling),
					MonthlyBooked = items.Where(i => i.State is SalesStates.Fulfilling or SalesStates.Complete).Sum(i => i.RecurringMonthly), Drafts = items.Count(i => i.State == SalesStates.Draft),
				},
			};
		}

		public async Task<SalesResult<SalesDetailDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var d = await Quotes(companyId).Where(x => x.Id == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var sales = d == null ? null : await mRepository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (d == null || sales == null) return SalesResult<SalesDetailDto>.Fail(SalesOutcome.QuoteNotFound);
			var today = await mDiscounts.TodayAsync(companyId, cancellationToken);

			var lines = await LinesAsync(id, cancellationToken);
			var company = await mRepository.GetQueryable<Company>(c => c.Id == d.BuyerCompanyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			var accountNumber = await mRepository.GetQueryable<CompanyInfo>(c => c.CompanyId == d.BuyerCompanyId).AsNoTracking().Select(c => c.AccountNumber).FirstOrDefaultAsync(cancellationToken);
			var email = await mRepository.GetQueryable<User>(u => u.Id == d.BuyerContactUserId).AsNoTracking().Select(u => u.Email).FirstOrDefaultAsync(cancellationToken);
			var term = await mRepository.GetQueryable<BillingPaymentTerm>(t => t.Id == sales.PaymentTermId).AsNoTracking().Select(t => t.Name).FirstOrDefaultAsync(cancellationToken);
			var code = await CodeOfAsync(id, cancellationToken);
			var terms = await (from link in mRepository.GetQueryable<BillingDocumentTerms>(l => l.DocumentId == id).AsNoTracking()
							   join v in mRepository.GetQueryable<BillingTermsVersion>().AsNoTracking() on link.TermsVersionId equals v.Id
							   select new { v.Id, v.Title, v.Version }).FirstOrDefaultAsync(cancellationToken);
			var revisions = await mRepository.GetQueryable<BillingQuoteRevision>(r => r.DocumentId == id).AsNoTracking().OrderByDescending(r => r.RevisionNo).ToListAsync(cancellationToken);
			var signature = await mRepository.GetQueryable<BillingQuoteSignature>(s => s.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (signature != null && TermsRules.Sha256(signature.Content) != signature.Sha256) return SalesResult<SalesDetailDto>.Fail(SalesOutcome.ContentChanged);
			var order = await OrderAsync(companyId, id, cancellationToken);
			if (order != null)
			{
				var orderId = await mRepository.GetQueryable<BillingDocument>(o => o.SellerCompanyId == companyId && o.DocumentTypeId == BillingDocumentType.Order && o.SourceQuoteId == id).AsNoTracking().Select(o => o.Id).FirstAsync(cancellationToken);
				order.Site = await OrderSites.ReadAsync(mRepository, orderId, cancellationToken);
				order.SiteMode = (await OrderSites.ModeAsync(mRepository, orderId, cancellationToken)).Mode;
				order.Shipments = await ShipmentReader.ReadAsync(mRepository, orderId, forSeller: true, cancellationToken);
			}
			var names = await NamesAsync(revisions.Select(r => (int?)r.SentByUserId).Append(d.BuyerContactUserId).Append(d.CreatedByUserId).Append(signature?.UserId), cancellationToken);

			return SalesResult<SalesDetailDto>.Ok(new SalesDetailDto
			{
				Id = d.Id, Number = d.Number, State = SalesStates.Of(d.StatusId, sales.IsWithdrawn, order?.StatusId), IsExpired = DocumentRules.IsExpired(d.StatusId, d.ExpiryDate, today),
				Version = DocumentRules.VersionOf(d.LatestUpdate), RevisionNo = sales.RevisionNo, BuyerCompanyId = d.BuyerCompanyId, AccountName = company, AccountNumber = AccountNumber(d.BuyerCompanyId, accountNumber),
				BuyerContactUserId = d.BuyerContactUserId ?? 0, ContactName = names.GetValueOrDefault(d.BuyerContactUserId ?? 0) ?? "", ContactEmail = email,
				IssueDate = d.IssueDate, ExpiryDate = d.ExpiryDate ?? d.IssueDate, CreationDate = DateTime.SpecifyKind(d.CreationDate, DateTimeKind.Utc), CreatedByName = names.GetValueOrDefault(d.CreatedByUserId) ?? "",
				SentAt = Utc(sales.SentAt), EmailedTo = sales.EmailedTo, ClosedAt = Utc(sales.ClosedAt), CloseReason = sales.CloseReason, IsWithdrawn = sales.IsWithdrawn,
				Lines = lines.Select(ToLine).ToList(), Subtotal = d.Subtotal, TaxLater = d.TaxLater, TaxRate = d.TaxRate, TaxAmount = d.TaxAmount, Total = d.Total, Credit = sales.CreditAmount, Due = d.Total - sales.CreditAmount,
				RecurringMonthly = d.RecurringMonthly, PaymentTermId = sales.PaymentTermId, PaymentTerm = term ?? "", ShipToAddress = sales.ShipToAddress, CustomerNotes = d.CustomerNote, InternalNotes = d.InternalNote,
				PromotionCode = code, PaymentMethods = sales.PaymentMethods, AccessFeeNote = revisions.Count > 0 ? SalesContent.Read<SalesSnapshot>(revisions[0].Content).AccessFeeNote : null,
				TermsVersionId = terms?.Id, TermsTitle = terms?.Title, TermsVersion = terms?.Version,
				Revisions = revisions.Select(r =>
				{
					var content = SalesContent.Read<SalesSnapshot>(r.Content);
					return new SalesRevisionDto
					{
						RevisionNo = r.RevisionNo, SentAt = DateTime.SpecifyKind(r.SentAt, DateTimeKind.Utc), SentByName = names.GetValueOrDefault(r.SentByUserId) ?? "", Message = r.Message,
						Changes = SalesContent.Read<List<string>>(r.Changes), Total = content.Total, RecurringMonthly = content.RecurringMonthly,
					};
				}).ToList(),
				Signature = signature == null ? null : new SalesSignatureDto
				{
					SignerName = signature.SignerName, UserName = names.GetValueOrDefault(signature.UserId) ?? "", SignedAt = DateTime.SpecifyKind(signature.SignedAt, DateTimeKind.Utc), IpAddress = signature.IpAddress,
					Sha256 = signature.Sha256, Copy = SalesContent.Read<SalesSignedCopy>(signature.Content),
				},
				Order = order,
			});
		}

		public async Task<SalesAccountListDto> AccountsAsync(int companyId, int userId, string? search, int limit, CancellationToken cancellationToken)
		{
			limit = Math.Clamp(limit, 1, OrderLimits.AccountLimitMax);
			var term = QuoteRules.Normalize(search)?.ToLowerInvariant();
			var rows = from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId != companyId).AsNoTracking()
					   join c in mRepository.GetQueryable<Company>(c => c.StatusId != CompanyStatus.Suspended && c.StatusId != CompanyStatus.Archived).AsNoTracking() on a.CompanyId equals c.Id
					   join i0 in mRepository.GetQueryable<CompanyInfo>().AsNoTracking() on c.Id equals i0.CompanyId into infos
					   from i in infos.DefaultIfEmpty()
					   select new
					   {
						   c.Id, c.Name, a.TaxExempt, a.DiscountPercent, a.PaymentTermId, a.PurchaseOrdersAllowed,
						   Number = string.IsNullOrWhiteSpace(i!.AccountNumber) ? "ORG-" + c.Id.ToString().PadLeft(5, '0') : i.AccountNumber!,
					   };
			if (term != null) rows = rows.Where(r => r.Name.ToLower().Contains(term) || r.Number.ToLower().Contains(term));
			var found = await rows.OrderBy(r => r.Name).ThenBy(r => r.Id).Take(limit + 1).ToListAsync(cancellationToken);
			var page = found.Take(limit).ToList();
			var ids = page.Select(r => r.Id).ToList();
			var people = ids.Count == 0 ? [] : await (
				from l in mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == companyId && l.ContactCompanyId != null && ids.Contains(l.ContactCompanyId.Value) && (l.OwnerUserId == null || l.OwnerUserId == userId)).AsNoTracking()
				join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on l.ContactUserId equals u.Id
				join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
				from i in infos.DefaultIfEmpty()
				select new { CompanyId = l.ContactCompanyId!.Value, u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }
			).ToListAsync(cancellationToken);
			var byCompany = people.GroupBy(p => p.CompanyId).ToDictionary(g => g.Key, g => g.Select(p => new SalesContactDto
				{
					UserId = p.Id, Name = QuoteRules.PersonName(p.InfoFirst, p.InfoLast, p.DisplayName, p.FirstName, p.LastName, p.UserName), Email = p.Email,
				}).DistinctBy(p => p.UserId).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.UserId).Take(OrderLimits.AccountContactsMax).ToList());
			return new SalesAccountListDto
			{
				Items = page.Select(r => new SalesAccountDto
				{
					CompanyId = r.Id, Name = r.Name, AccountNumber = r.Number, TaxExempt = r.TaxExempt, DiscountPercent = r.DiscountPercent, PaymentTermId = r.PaymentTermId, PurchaseOrdersAllowed = r.PurchaseOrdersAllowed, Contacts = byCompany.GetValueOrDefault(r.Id) ?? [],
				}).ToList(),
				HasMore = found.Count > limit,
			};
		}

		public async Task<SalesResult<SalesPreviewResultDto>> PreviewAsync(int companyId, int userId, SalesPreviewDto request, CancellationToken cancellationToken)
		{
			BillingDocument? quote = null;
			if (request.QuoteId is { } quoteId)
			{
				quote = await Quotes(companyId).Where(d => d.Id == quoteId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
				if (quote == null) return SalesResult<SalesPreviewResultDto>.Fail(SalesOutcome.QuoteNotFound);
			}
			var p = await mPricer.PriceAsync(companyId, userId, request, quote?.Id, false, cancellationToken);
			// An unknown code is a problem on the screen, not a refused preview.
			if (p.Errors.Keys.Any(k => k != "PromotionCode")) return SalesResult<SalesPreviewResultDto>.Fail(SalesOutcome.Invalid, errors: p.Errors);
			if (p.Errors.Count > 0)
			{
				var problem = p.CodeProblem;
				request.PromotionCode = null;
				p = await mPricer.PriceAsync(companyId, userId, request, quote?.Id, false, cancellationToken);
				if (p.Errors.Count > 0) return SalesResult<SalesPreviewResultDto>.Fail(SalesOutcome.Invalid, errors: p.Errors);
				p.CodeProblem = problem;
				if (problem != null) p.Problems.Add(problem);
			}
			var changes = new List<string>();
			if (quote?.StatusId == BillingDocumentStatus.Sent && await LastRevisionAsync(quote.Id, cancellationToken) is { } last)
			{
				changes = SalesRules.Changes(SalesContent.Read<SalesSnapshot>(last.Content), p.Snapshot(quote.Number, last.RevisionNo + 1, p.Today, request));
				var offered = await mRepository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == quote.Id).AsNoTracking().Select(s => s.PaymentMethods).FirstAsync(cancellationToken);
				if (!offered.SequenceEqual(Methods(request))) changes.Add("Payment methods offered updated");
			}
			return SalesResult<SalesPreviewResultDto>.Ok(new SalesPreviewResultDto
			{
				Lines = p.Lines.Select(ToLine).ToList(), Subtotal = p.Totals.Subtotal, TaxLater = p.TaxLater, TaxRate = p.TaxRate, TaxAmount = p.Totals.TaxAmount, Total = p.Totals.Total, Credit = p.Credit, CreditLeft = p.CreditLeft, Due = p.Due,
				RecurringMonthly = p.Totals.RecurringMonthly, PromotionCode = p.Code, PromotionProblem = p.CodeProblem, AccountDiscountPercent = p.AccountDiscount,
				AccountDiscountReplaced = p.Code != null && p.AccountDiscount > 0, Problems = p.Problems, Warnings = p.Warnings, Changes = changes, AccessFeeNote = p.AccessFeeNote,
			});
		}

		// ---------------------------------------------------------------- draft

		public async Task<SalesResult<SalesDetailDto>> CreateAsync(int companyId, int userId, SalesQuoteWriteDto request, CancellationToken cancellationToken)
		{
			var created = await StockTransactions.RunAsync<SalesResult<int>>(mRepository, async () =>
			{
				var p = await mPricer.PriceAsync(companyId, userId, request, null, false, cancellationToken);
				if (p.Errors.Count > 0) return (SalesResult<int>.Fail(SalesOutcome.Invalid, errors: p.Errors), false);
				if (request.ExpiryDate < p.Today) return (SalesResult<int>.Fail(SalesOutcome.Invalid, errors: PastExpiry()), false);
				var now = mTime.GetUtcNow().UtcDateTime;
				var doc = new BillingDocument
				{
					SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Quote, ContextId = BillingDocumentContext.Platform, StatusId = BillingDocumentStatus.Draft,
					Number = await mNumbers.NextAsync(companyId, BillingDocumentType.Quote, p.Today.Year, cancellationToken),
					BuyerCompanyId = request.BuyerCompanyId, IssueDate = p.Today, CreatedByUserId = userId, CreationDate = now,
				};
				Apply(doc, p, request);
				mRepository.Create(doc);
				await mRepository.SaveAsync(cancellationToken);
				var sales = new BillingSalesQuote { DocumentId = doc.Id, RevisionNo = 1 };
				Apply(sales, p, request);
				mRepository.Create(sales);
				await WriteLinesAsync(doc.Id, p, cancellationToken);
				await LinkAsync(doc.Id, p.NamedCode?.Id, request.TermsVersionId, cancellationToken);
				if (request.RequestId is { } requestId && !await QuoteRequests.LinkAsync(mRepository, companyId, requestId, request.BuyerCompanyId, doc.Id, cancellationToken))
					return (SalesResult<int>.Fail(SalesOutcome.Invalid, errors: new Dictionary<string, string[]> { ["RequestId"] = ["This quote request is from another customer, is closed, or already has a quote."] }), false);
				await mRepository.SaveAsync(cancellationToken);
				return (SalesResult<int>.Ok(doc.Id), true);
			}, cancellationToken);
			mRepository.DbContext.ChangeTracker.Clear();
			return created.Outcome == SalesOutcome.Done ? await GetAsync(companyId, created.Value, cancellationToken) : SalesResult<SalesDetailDto>.Fail(created.Outcome, errors: created.Errors);
		}

		public async Task<SalesResult<SalesDetailDto>> UpdateAsync(int companyId, int userId, int id, SalesQuotePutDto request, CancellationToken cancellationToken)
		{
			var saved = await RunAsync<int>(async () =>
			{
				var (doc, sales) = await LockAsync(companyId, id, cancellationToken);
				if (doc == null || sales == null) return SalesResult<int>.Fail(SalesOutcome.QuoteNotFound);
				if (doc.StatusId != BillingDocumentStatus.Draft) return SalesResult<int>.Fail(SalesOutcome.StatusChanged);
				if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) return SalesResult<int>.Fail(SalesOutcome.Changed);
				var p = await mPricer.PriceAsync(companyId, userId, request, id, false, cancellationToken);
				if (p.Errors.Count > 0) return SalesResult<int>.Fail(SalesOutcome.Invalid, errors: p.Errors);
				if (request.ExpiryDate < doc.IssueDate) return SalesResult<int>.Fail(SalesOutcome.Invalid, errors: PastExpiry());
				Apply(doc, p, request);
				Apply(sales, p, request);
				Touch(doc);
				await WriteLinesAsync(id, p, cancellationToken);
				await LinkAsync(id, p.NamedCode?.Id, request.TermsVersionId, cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				return SalesResult<int>.Ok(id);
			}, cancellationToken);
			return saved.Outcome == SalesOutcome.Done ? await GetAsync(companyId, id, cancellationToken) : SalesResult<SalesDetailDto>.Fail(saved.Outcome, errors: saved.Errors);
		}

		/// <summary>A document cannot expire before it was issued.</summary>
		private static Dictionary<string, string[]> PastExpiry() => new() { ["ExpiryDate"] = ["The last day cannot be before the quote's date."] };

		// ---------------------------------------------------------------- send and revise

		public async Task<SalesResult<SalesSentDto>> SendAsync(int companyId, int userId, int id, SalesSendDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			var sent = await RunAsync<bool>(async () =>
			{
				var (doc, sales) = await LockAsync(companyId, id, cancellationToken);
				if (doc == null || sales == null) return SalesResult<bool>.Fail(SalesOutcome.QuoteNotFound);
				if (doc.StatusId != BillingDocumentStatus.Draft) return SalesResult<bool>.Fail(SalesOutcome.StatusChanged);
				if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) return SalesResult<bool>.Fail(SalesOutcome.Changed);
				// The draft as stored: a price typed by hand stays, every other one is calculated again.
				var stored = await LinesAsync(id, cancellationToken);
				var input = new SalesQuoteWriteDto
				{
					BuyerCompanyId = doc.BuyerCompanyId, BuyerContactUserId = doc.BuyerContactUserId ?? 0,
					Lines = stored.Select(l => new SalesLineInDto { ProductId = l.Line.ProductId ?? 0, Quantity = l.Line.Quantity, ManualPrice = l.Sales.IsManualPrice ? l.Line.UnitPrice : null }).ToList(),
					PromotionCode = await CodeOfAsync(id, cancellationToken),
					TermsVersionId = await mRepository.GetQueryable<BillingDocumentTerms>(t => t.DocumentId == id).AsNoTracking().Select(t => (int?)t.TermsVersionId).FirstOrDefaultAsync(cancellationToken),
					UseCredit = sales.CreditAmount > 0, PaymentTermId = sales.PaymentTermId, ShipToAddress = sales.ShipToAddress, ExpiryDate = doc.ExpiryDate, CustomerNotes = doc.CustomerNote, InternalNotes = doc.InternalNote, PaymentMethods = sales.PaymentMethods.Count == 0 ? null : sales.PaymentMethods,
				};
				var p = await mPricer.PriceAsync(companyId, userId, input, id, true, cancellationToken);
				if (Refusal(p, request.ExpectedTotal, request.ExpectedMonthly, request.ExpectedCredit, request.QuantitiesConfirmed) is { } refusal) return refusal;
				return SalesResult<bool>.Ok(await PublishAsync(userId, doc, sales, p, input, 1, null, [], portalUrl, cancellationToken));
			}, cancellationToken);
			return await SentAsync(companyId, id, sent, cancellationToken);
		}

		public async Task<SalesResult<SalesSentDto>> ReviseAsync(int companyId, int userId, int id, SalesReviseDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			if (request.Message?.Trim().Length > SalesQuoteLimits.Message)
				return SalesResult<SalesSentDto>.Fail(SalesOutcome.Invalid, errors: new Dictionary<string, string[]> { ["Message"] = [$"At most {SalesQuoteLimits.Message} characters."] });
			var sent = await RunAsync<bool>(async () =>
			{
				var (doc, sales) = await LockAsync(companyId, id, cancellationToken);
				if (doc == null || sales == null) return SalesResult<bool>.Fail(SalesOutcome.QuoteNotFound);
				if (doc.StatusId != BillingDocumentStatus.Sent) return SalesResult<bool>.Fail(SalesOutcome.StatusChanged);
				if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) return SalesResult<bool>.Fail(SalesOutcome.Changed);
				if (request.BuyerCompanyId != doc.BuyerCompanyId)
					return SalesResult<bool>.Fail(SalesOutcome.Invalid, errors: new Dictionary<string, string[]> { ["BuyerCompanyId"] = ["The account of a sent quote cannot be changed."] });
				var p = await mPricer.PriceAsync(companyId, userId, request, id, true, cancellationToken);
				if (Refusal(p, request.ExpectedTotal, request.ExpectedMonthly, request.ExpectedCredit, request.QuantitiesConfirmed) is { } refusal) return refusal;
				var last = await LastRevisionAsync(id, cancellationToken);
				var changes = last == null ? [] : SalesRules.Changes(SalesContent.Read<SalesSnapshot>(last.Content), p.Snapshot(doc.Number, last.RevisionNo + 1, p.Today, request));
				if (!sales.PaymentMethods.SequenceEqual(Methods(request))) changes.Add("Payment methods offered updated");
				if (changes.Count == 0) return SalesResult<bool>.Fail(SalesOutcome.NoChange);
				await ReleaseAsync(id, cancellationToken);
				return SalesResult<bool>.Ok(await PublishAsync(userId, doc, sales, p, request, sales.RevisionNo + 1, QuoteRules.Normalize(request.Message), changes, portalUrl, cancellationToken));
			}, cancellationToken);
			return await SentAsync(companyId, id, sent, cancellationToken);
		}

		private static SalesResult<bool>? Refusal(SalesPricing p, decimal total, decimal monthly, decimal credit, bool confirmed)
		{
			if (p.Errors.Count > 0) return SalesResult<bool>.Fail(SalesOutcome.Invalid, errors: p.Errors);
			if (p.Problems.Count > 0) return SalesResult<bool>.Fail(SalesOutcome.CannotSend, string.Join(' ', p.Problems));
			if (p.Totals.Total != total || p.Totals.RecurringMonthly != monthly || p.Credit != credit) return SalesResult<bool>.Fail(SalesOutcome.PricesChanged);
			return p.Warnings.Count > 0 && !confirmed ? SalesResult<bool>.Fail(SalesOutcome.QuantitiesDiffer, string.Join(' ', p.Warnings)) : null;
		}

		/// <summary>Everything of a send, in the caller's transaction: the quote, its terms and code, the credit set aside, the revision and the one email. True when the email is on its way.</summary>
		private async Task<bool> PublishAsync(int userId, BillingDocument doc, BillingSalesQuote sales, SalesPricing p, SalesQuoteWriteDto input, int revisionNo, string? message, List<string> changes,
			string? portalUrl, CancellationToken cancellationToken)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			Apply(doc, p, input);
			Apply(sales, p, input);
			doc.StatusId = BillingDocumentStatus.Sent;
			doc.IssueDate = p.Today;
			sales.RevisionNo = revisionNo;
			sales.SentAt = now;
			sales.SentByUserId = userId;
			Touch(doc);
			await WriteLinesAsync(doc.Id, p, cancellationToken);
			await LinkAsync(doc.Id, p.NamedCode?.Id, p.Terms!.Id, cancellationToken);
			await SetAsideAsync(doc, p, userId, now, cancellationToken);
			var content = SalesContent.Write(p.Snapshot(doc.Number, revisionNo, p.Today, input));
			mRepository.Create(new BillingQuoteRevision
			{
				DocumentId = doc.Id, RevisionNo = revisionNo, SentAt = now, SentByUserId = userId, Message = message, Changes = SalesContent.Write(changes), Content = content, Sha256 = TermsRules.Sha256(content),
			});

			var emailed = false;
			if (p.ContactEmail is { } address && portalUrl != null)
			{
				try
				{
					var wording = await EmailTemplates.ForAsync(mRepository, doc.SellerCompanyId, revisionNo == 1 ? EmailTemplateKind.NewQuote : EmailTemplateKind.RevisedQuote,
						p.ContactName, p.SellerName, doc.Number, cancellationToken);
					mSender.CreateEmail(mRepository, new EmailMessage
					{
						To = address, ToName = p.ContactName, ReplyTo = wording.ReplyTo,
						Subject = wording.Subject ?? (revisionNo == 1 ? $"Quote {doc.Number} from {p.SellerName}" : $"Quote {doc.Number} from {p.SellerName} was revised"),
						Text = EmailText(p, doc.Number, revisionNo, input.ExpiryDate!.Value, $"{portalUrl}/admin/billing/quotes?view=purchased&quote={doc.Id}", wording.Opening),
					});
					emailed = true;
				}
				// The quote is still sent and visible. The message may hold the address, so only its kind is logged.
				catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException)
				{
					mLogger.LogWarning("No email for quote {DocumentId}: {Error}", doc.Id, e.GetType().Name);
				}
			}
			sales.EmailedTo = emailed ? p.ContactEmail : null;
			await mRepository.SaveAsync(cancellationToken);
			await PageNotices.TellAsync(mRepository, NoticePage.BuyerQuotes, doc.BuyerCompanyId, userId, revisionNo == 1 ? $"Quote {doc.Number} received" : $"Quote {doc.Number} revised",
				[$"From {p.SellerName}", PageNotices.Total(p.Due)], NoticePage.BuyerQuotes.Record("quote", doc.Id), now, cancellationToken);
			return emailed;
		}

		public async Task<SalesResult<SalesReminderDto>> RemindAsync(int companyId, int userId, int id, string? portalUrl, CancellationToken cancellationToken) =>
			await RunAsync<SalesReminderDto>(async () =>
			{
				// The quote row is locked, so two reminders cannot both find that none went today.
				var (doc, sales) = await LockAsync(companyId, id, cancellationToken);
				if (doc == null || sales == null) return SalesResult<SalesReminderDto>.Fail(SalesOutcome.QuoteNotFound);
				var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
				var today = CompanyToday.In(zone, mTime.GetUtcNow(), out _);
				if (doc.StatusId != BillingDocumentStatus.Sent) return SalesResult<SalesReminderDto>.Fail(SalesOutcome.StatusChanged);
				if (DocumentRules.IsExpired(doc.StatusId, doc.ExpiryDate, today)) return SalesResult<SalesReminderDto>.Fail(SalesOutcome.CannotSend, "The quote has expired.");
				var last = await mRepository.GetQueryable<BillingQuoteReminder>(m => m.QuoteId == id).MaxAsync(m => (DateTime?)m.SentAt, cancellationToken);
				if (last is { } sentAt && CompanyToday.DateOf(zone, DateTime.SpecifyKind(sentAt, DateTimeKind.Utc)) == today)
					return SalesResult<SalesReminderDto>.Fail(SalesOutcome.CannotSend, "A reminder was already sent today.");
				var contactId = doc.BuyerContactUserId;
				var address = QuoteRules.Normalize(await mRepository.GetQueryable<User>(u => u.Id == contactId).AsNoTracking().Select(u => u.Email).FirstOrDefaultAsync(cancellationToken));
				if (address == null) return SalesResult<SalesReminderDto>.Fail(SalesOutcome.CannotSend, "The contact of this quote has no email address.");
				if (portalUrl == null) return SalesResult<SalesReminderDto>.Fail(SalesOutcome.CannotSend, "The portal address is not set up, so no reminder can be sent.");

				var seller = await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).FirstAsync(cancellationToken);
				var name = (await NamesAsync([contactId], cancellationToken)).GetValueOrDefault(contactId ?? 0);
				var wording = await EmailTemplates.ForAsync(mRepository, companyId, EmailTemplateKind.QuoteReminder, name, seller, doc.Number, cancellationToken);
				var lines = new List<string> { wording.Opening ?? $"{seller} reminds you of quote {doc.Number}.", "" };
				if (wording.Opening != null) lines.Add($"From: {seller}");
				lines.Add($"One-time total: {SalesRules.Money(doc.Total - sales.CreditAmount)}");
				if (doc.RecurringMonthly > 0) lines.Add($"Monthly: {SalesRules.Money(doc.RecurringMonthly)}");
				lines.Add($"Valid until: {SalesRules.Day(doc.ExpiryDate!.Value)}");
				lines.Add("");
				lines.Add($"Sign in to read and sign it: {portalUrl}/admin/billing/quotes?view=purchased&quote={doc.Id}");
				try
				{
					mSender.CreateEmail(mRepository, new EmailMessage { To = address, ToName = name, ReplyTo = wording.ReplyTo, Subject = wording.Subject ?? $"Reminder: quote {doc.Number} from {seller}", Text = string.Join('\n', lines) + "\n" });
				}
				// Only the kind is logged: the message may hold the address. Nothing is stored.
				catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException)
				{
					mLogger.LogWarning("No reminder email for quote {DocumentId}: {Error}", doc.Id, e.GetType().Name);
					return SalesResult<SalesReminderDto>.Fail(SalesOutcome.CannotSend, "The reminder could not be sent.");
				}
				var now = mTime.GetUtcNow().UtcDateTime;
				mRepository.Create(new BillingQuoteReminder { SellerCompanyId = companyId, QuoteId = doc.Id, SentByUserId = userId, SentAt = now, SentTo = address });
				await mRepository.SaveAsync(cancellationToken);
				await PageNotices.TellAsync(mRepository, NoticePage.BuyerQuotes, doc.BuyerCompanyId, userId, $"Reminder: quote {doc.Number}",
					[$"From {seller}", PageNotices.Total(doc.Total - sales.CreditAmount)], NoticePage.BuyerQuotes.Record("quote", doc.Id), now, cancellationToken);
				return SalesResult<SalesReminderDto>.Ok(new SalesReminderDto { SentTo = address, SentAt = now });
			}, cancellationToken);

		private static string EmailText(SalesPricing p, string number, int revisionNo, DateOnly lastDay, string link, string? opening)
		{
			var lines = new List<string> { opening ?? (revisionNo == 1 ? $"{p.SellerName} sent you quote {number}." : $"{p.SellerName} revised quote {number}."), "" };
			// A company's own text may leave its name out, so who it is from is then said with the facts.
			if (opening != null) lines.Add($"From: {p.SellerName}");
			lines.Add($"One-time total: {SalesRules.Money(p.Due)}");
			if (p.Totals.RecurringMonthly > 0) lines.Add($"Monthly: {SalesRules.Money(p.Totals.RecurringMonthly)}");
			lines.Add($"Valid until: {SalesRules.Day(lastDay)}");
			lines.Add("");
			lines.Add($"Sign in to read and sign it: {link}");
			return string.Join('\n', lines) + "\n";
		}

		private async Task SetAsideAsync(BillingDocument doc, SalesPricing p, int userId, DateTime now, CancellationToken cancellationToken)
		{
			var remaining = p.Credit;
			if (remaining <= 0) return;
			var entries = mDiscounts.CountingEntries(doc.Id, p.Today);
			var credits = await mRepository.GetQueryable<BillingAccountCredit>(c => c.SellerCompanyId == doc.SellerCompanyId && c.BuyerCompanyId == doc.BuyerCompanyId && c.VoidedAt == null).AsNoTracking()
				.OrderBy(c => c.Id).Select(c => new { c.Id, c.Amount, Taken = entries.Where(e => e.CreditId == c.Id).Sum(e => (decimal?)e.Amount) ?? 0 }).ToListAsync(cancellationToken);
			foreach (var credit in credits)
			{
				var take = Math.Min(remaining, PromotionRules.CreditLeft(credit.Amount, false, credit.Taken));
				if (take <= 0) continue;
				mRepository.Create(new BillingAccountCreditEntry { CreditId = credit.Id, DocumentId = doc.Id, KindId = CreditEntryKind.SetAside, Amount = take, CreatedByUserId = userId, CreationDate = now });
				remaining -= take;
				if (remaining <= 0) break;
			}
		}

		private async Task<SalesResult<SalesSentDto>> SentAsync(int companyId, int id, SalesResult<bool> sent, CancellationToken cancellationToken)
		{
			if (sent.Outcome != SalesOutcome.Done) return SalesResult<SalesSentDto>.Fail(sent.Outcome, sent.Message, sent.Errors);
			var detail = await GetAsync(companyId, id, cancellationToken);
			return SalesResult<SalesSentDto>.Ok(new SalesSentDto { EmailSent = sent.Value, Quote = detail.Value! });
		}

		// ---------------------------------------------------------------- withdraw

		public async Task<SalesResult<SalesDetailDto>> WithdrawAsync(int companyId, int userId, int id, SalesReasonDto request, CancellationToken cancellationToken)
		{
			var reason = QuoteRules.Normalize(request.Reason);
			if (reason == null || reason.Length > SalesQuoteLimits.CloseReason)
				return SalesResult<SalesDetailDto>.Fail(SalesOutcome.Invalid, errors: new Dictionary<string, string[]> { ["Reason"] = [$"Enter a reason of at most {SalesQuoteLimits.CloseReason} characters."] });
			var done = await RunAsync<int>(async () =>
			{
				var (doc, sales) = await LockAsync(companyId, id, cancellationToken);
				if (doc == null || sales == null) return SalesResult<int>.Fail(SalesOutcome.QuoteNotFound);
				if (doc.StatusId != BillingDocumentStatus.Sent) return SalesResult<int>.Fail(SalesOutcome.StatusChanged);
				if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) return SalesResult<int>.Fail(SalesOutcome.Changed);
				doc.StatusId = BillingDocumentStatus.Declined;
				sales.IsWithdrawn = true;
				sales.ClosedAt = mTime.GetUtcNow().UtcDateTime;
				sales.ClosedByUserId = userId;
				sales.CloseReason = reason;
				await ReleaseAsync(id, cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				return SalesResult<int>.Ok(id);
			}, cancellationToken);
			return done.Outcome == SalesOutcome.Done ? await GetAsync(companyId, id, cancellationToken) : SalesResult<SalesDetailDto>.Fail(done.Outcome, errors: done.Errors);
		}

		// ---------------------------------------------------------------- shared

		private IQueryable<BillingDocument> Quotes(int companyId) =>
			mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Platform);

		/// <summary>One transaction, committed only when the work succeeded; a row that moved under it answers <see cref="SalesOutcome.Changed"/>.</summary>
		private async Task<SalesResult<T>> RunAsync<T>(Func<Task<SalesResult<T>>> work, CancellationToken cancellationToken)
		{
			try
			{
				return await StockTransactions.RunAsync<SalesResult<T>>(mRepository, async () =>
				{
					var result = await work();
					return (result, result.Outcome == SalesOutcome.Done);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { return SalesResult<T>.Fail(SalesOutcome.Changed); }
			finally { mRepository.DbContext.ChangeTracker.Clear(); }
		}

		/// <summary>The quote row, locked for the transaction, and its sales row. Nulls for another seller's quote and for one made on the old Billing pages.</summary>
		private async Task<(BillingDocument? Doc, BillingSalesQuote? Sales)> LockAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var quoteType = BillingDocumentType.Quote;
			var platform = BillingDocumentContext.Platform;
			var doc = (await mRepository.DbContext.Set<BillingDocument>()
				.FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {quoteType} AND \"ContextId\" = {platform} FOR UPDATE")
				.ToListAsync(cancellationToken)).SingleOrDefault();
			var sales = doc == null ? null : await mRepository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == id).SingleOrDefaultAsync(cancellationToken);
			return (doc, sales);
		}

		private static void Apply(BillingDocument doc, SalesPricing p, SalesQuoteWriteDto input)
		{
			doc.BuyerContactUserId = input.BuyerContactUserId;
			doc.BuyerCompanyId = input.BuyerCompanyId;
			doc.ExpiryDate = input.ExpiryDate;
			doc.TaxRate = p.TaxRate;
			doc.TaxLater = p.TaxLater;
			doc.Subtotal = p.Totals.Subtotal;
			doc.TaxAmount = p.Totals.TaxAmount;
			doc.Total = p.Totals.Total;
			doc.RecurringMonthly = p.Totals.RecurringMonthly;
			doc.CustomerNote = QuoteRules.Normalize(input.CustomerNotes);
			doc.InternalNote = QuoteRules.Normalize(input.InternalNotes);
		}

		private static void Apply(BillingSalesQuote sales, SalesPricing p, SalesQuoteWriteDto input)
		{
			sales.PaymentTermId = input.PaymentTermId;
			sales.ShipToAddress = QuoteRules.Normalize(input.ShipToAddress);
			sales.CreditAmount = p.Credit;
			sales.PaymentMethods = Methods(input);
		}

		private static List<short> Methods(SalesQuoteWriteDto input) => input.PaymentMethods?.Distinct().Order().ToList() ?? [];

		/// <summary>A change of the lines alone must still move the document's version.</summary>
		private void Touch(BillingDocument doc) => mRepository.DbContext.Entry(doc).Property(d => d.Total).IsModified = true;

		/// <summary>The lines as a whole: the old ones go (their sales rows with them), the new ones come. Saves once for the line ids.</summary>
		private async Task WriteLinesAsync(int documentId, SalesPricing p, CancellationToken cancellationToken)
		{
			await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == documentId).ExecuteDeleteAsync(cancellationToken);
			foreach (var line in p.Lines)
			{
				line.Line.Id = 0;
				line.Line.DocumentId = documentId;
				mRepository.Create(line.Line);
			}
			await mRepository.SaveAsync(cancellationToken);
			foreach (var line in p.Lines)
			{
				line.Sales.Id = 0;
				line.Sales.LineId = line.Line.Id;
				mRepository.Create(line.Sales);
			}
		}

		/// <summary>The quote's code and terms version; null removes the link.</summary>
		private async Task LinkAsync(int documentId, int? codeId, int? termsVersionId, CancellationToken cancellationToken)
		{
			await mRepository.GetQueryable<BillingDocumentPromotion>(l => l.DocumentId == documentId).ExecuteDeleteAsync(cancellationToken);
			await mRepository.GetQueryable<BillingDocumentTerms>(l => l.DocumentId == documentId).ExecuteDeleteAsync(cancellationToken);
			if (codeId is { } code) mRepository.Create(new BillingDocumentPromotion { DocumentId = documentId, PromotionCodeId = code });
			if (termsVersionId is { } version) mRepository.Create(new BillingDocumentTerms { DocumentId = documentId, TermsVersionId = version });
		}

		private async Task ReleaseAsync(int documentId, CancellationToken cancellationToken)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			await mRepository.GetQueryable<BillingAccountCreditEntry>(e => e.DocumentId == documentId && e.KindId == CreditEntryKind.SetAside && e.ReleasedAt == null)
				.ExecuteUpdateAsync(s => s.SetProperty(e => e.ReleasedAt, (DateTime?)now), cancellationToken);
		}

		private async Task<string?> CodeOfAsync(int documentId, CancellationToken cancellationToken) =>
			await (from link in mRepository.GetQueryable<BillingDocumentPromotion>(l => l.DocumentId == documentId).AsNoTracking()
				   join c in mRepository.GetQueryable<BillingPromotionCode>().AsNoTracking() on link.PromotionCodeId equals c.Id
				   select c.Code).FirstOrDefaultAsync(cancellationToken);

		private async Task<BillingQuoteRevision?> LastRevisionAsync(int documentId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<BillingQuoteRevision>(r => r.DocumentId == documentId).AsNoTracking().OrderByDescending(r => r.RevisionNo).FirstOrDefaultAsync(cancellationToken);

		private async Task<List<SalesPricedLine>> LinesAsync(int documentId, CancellationToken cancellationToken) =>
			(await (from l in mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == documentId).AsNoTracking()
					join s in mRepository.GetQueryable<BillingSalesLine>().AsNoTracking() on l.Id equals s.LineId
					orderby l.Position
					select new { Line = l, Sales = s }).ToListAsync(cancellationToken)).Select(x => new SalesPricedLine(x.Line, x.Sales)).ToList();

		private async Task<SalesOrderDto?> OrderAsync(int companyId, int quoteId, CancellationToken cancellationToken)
		{
			var order = await mRepository.GetQueryable<BillingDocument>(o => o.SellerCompanyId == companyId && o.DocumentTypeId == BillingDocumentType.Order && o.SourceQuoteId == quoteId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (order == null) return null;
			var lines = await LinesAsync(order.Id, cancellationToken);
			var ids = lines.Select(l => l.Line.Id).ToList();
			var progress = await mRepository.GetQueryable<BillingOrderLineProgress>(p => ids.Contains(p.LineId)).AsNoTracking().ToDictionaryAsync(p => p.LineId, cancellationToken);
			var charges = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == companyId && c.OrderId == order.Id).AsNoTracking().ToDictionaryAsync(c => c.OrderLineId, cancellationToken);
			var chargeIds = charges.Values.Select(c => c.Id).ToList();
			var pauses = chargeIds.Count == 0 ? [] : await mRepository.GetQueryable<BillingRecurringPause>(p => chargeIds.Contains(p.ChargeId)).AsNoTracking().ToListAsync(cancellationToken);
			// The first days that are never billed, by the rule of the run: stopped or cancelled in the start month or before, or cancelled before pauses were recorded.
			bool NeverBilled(BillingRecurringCharge? charge, DateOnly start)
			{
				if (charge == null) return false;
				var month = DocumentRules.FirstOfMonth(start);
				var mine = pauses.Where(p => p.ChargeId == charge.Id).ToList();
				return mine.Any(p => p.FromMonth <= month && (p.ToMonth == null || month < p.ToMonth)) || (order.StatusId == BillingDocumentStatus.Cancelled && mine.Count == 0);
			}
			var invoice = await mRepository.GetQueryable<BillingDocument>(i => i.SellerCompanyId == companyId && i.DocumentTypeId == BillingDocumentType.Invoice && i.SourceOrderId == order.Id).AsNoTracking()
				.OrderByDescending(i => i.Id).Select(i => new { i.Id, i.Number, i.StatusId }).FirstOrDefaultAsync(cancellationToken);
			return new SalesOrderDto
			{
				PurchaseOrderNumber = order.PurchaseOrderNumber,
				Id = order.Id, Number = order.Number, StatusId = order.StatusId, Version = DocumentRules.VersionOf(order.LatestUpdate), ClosedAt = Utc(order.ClosedAt), CancelReason = order.CancelReason,
				InvoiceId = invoice?.Id, InvoiceNumber = invoice?.Number, InvoiceStatusId = invoice?.StatusId,
				Lines = lines.Select(l =>
				{
					var p = progress.GetValueOrDefault(l.Line.Id);
					var charge = charges.GetValueOrDefault(l.Line.Id);
					return new SalesOrderLineDto
					{
						LineId = l.Line.Id, Name = l.Line.Name, Sku = l.Line.Sku, PartNumber = l.Sales.PartNumber, Unit = l.Line.Unit, CategoryId = l.Sales.CategoryId, Quantity = (int)l.Line.Quantity,
						UnitPrice = l.Line.UnitPrice, LineAmount = l.Line.LineAmount, IsRecurring = l.Line.IsRecurring, DeliveryId = l.Sales.DeliveryId, StartDays = l.Sales.StartDays,
						ShippedDate = p?.ShippedDate, Carrier = p?.Carrier, TrackingNumber = p?.TrackingNumber, DeliveredDate = p?.DeliveredDate, DoneDate = p?.DoneDate, BillingEnabledDate = p?.BillingEnabledDate,
						BillingStartDate = p?.BillingStartDate, FirstDaysBilled = p?.BillingStartDate is not { } start || NeverBilled(charge, start) ? null : p.FirstDaysBilled, StartMonth = charge?.StartMonth, StoppedFrom = charge?.StoppedFrom,
					};
				}).ToList(),
			};
		}

		private async Task<Dictionary<int, string>> NamesAsync(IEnumerable<int?> userIds, CancellationToken cancellationToken)
		{
			var ids = userIds.Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
			return (await (from u in mRepository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking()
						   join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
						   from i in infos.DefaultIfEmpty()
						   select new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).ToListAsync(cancellationToken))
				.DistinctBy(u => u.Id).ToDictionary(u => u.Id, u => QuoteRules.PersonName(u.InfoFirst, u.InfoLast, u.DisplayName, u.FirstName, u.LastName, u.UserName));
		}

		private static SalesLineDto ToLine(SalesPricedLine l) => new()
		{
			LineId = l.Line.Id, ProductId = l.Line.ProductId ?? 0, Sku = l.Line.Sku, PartNumber = l.Sales.PartNumber, Name = l.Line.Name, Description = l.Line.Description, Unit = l.Line.Unit,
			CategoryId = l.Sales.CategoryId, SectionName = l.Sales.SectionName, Group = l.Sales.Group, Quantity = (int)l.Line.Quantity, UnitPrice = l.Line.UnitPrice, ListPrice = l.Sales.ListPrice,
			LineAmount = l.Line.LineAmount, IsRecurring = l.Line.IsRecurring, Taxable = l.Sales.Taxable, DeliveryId = l.Sales.DeliveryId, RequiredProductId = l.Sales.RequiredProductId, StartDays = l.Sales.StartDays,
			TierFromQty = l.Sales.TierFromQty, IsManualPrice = l.Sales.IsManualPrice, Reduction = l.Sales.Reduction,
		};

		private static string AccountNumber(int companyId, string? stored) => string.IsNullOrWhiteSpace(stored) ? $"ORG-{companyId:D5}" : stored;

		private static DateTime? Utc(DateTime? value) => value is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;

		private readonly IRepository mRepository;
		private readonly ISalesQuotePricer mPricer;
		private readonly IDiscountRuleService mDiscounts;
		private readonly IDocumentNumberService mNumbers;
		private readonly ICompanySettingsService mSettings;
		private readonly INotificationSender mSender;
		private readonly TimeProvider mTime;
		private readonly ILogger<SalesQuotesService> mLogger;
	}

	/// <summary>The one word a quote and its order show.</summary>
	public static class SalesStates
	{
		public const string Draft = "draft";
		public const string Sent = "sent";
		public const string Fulfilling = "fulfilling";
		public const string Complete = "complete";
		public const string Declined = "declined";
		public const string Cancelled = "cancelled";

		public static string Of(short quoteStatus, bool withdrawn, short? orderStatus) => quoteStatus switch
		{
			BillingDocumentStatus.Draft => Draft,
			BillingDocumentStatus.Sent => Sent,
			BillingDocumentStatus.Declined => withdrawn ? Cancelled : Declined,
			BillingDocumentStatus.Accepted => orderStatus == BillingDocumentStatus.Completed ? Complete : orderStatus == BillingDocumentStatus.Cancelled ? Cancelled : Fulfilling,
			_ => Cancelled,
		};
	}
}
