using api_server.Notifications;
using api_server.CompanySettings;
using api_server.Jobs;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.Jobs;
using db_model.SalesManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Globalization;
using System.Text;

namespace api_server.BillingManagement
{
	public interface IInvoicesService
	{
		/// <summary>Today in the seller's zone, the rate about to be copied, the payment methods and the terms.</summary>
		Task<InvoiceSettingsDto> GetSettingsAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>One page of the seller's invoices with the KPI summary of the whole book, or of the job invoices with <c>JobsOnly</c>.</summary>
		Task<InvoiceListDto> ListAsync(int companyId, InvoiceListQuery query, CancellationToken cancellationToken);

		/// <summary>Every invoice the list's query matches, in its order, as a CSV file; no paging.</summary>
		Task<(byte[] Content, string FileName)> ExportAsync(int companyId, InvoiceListQuery query, CancellationToken cancellationToken);

		/// <summary>InvoiceNotFound on failure (also another seller's invoice).</summary>
		Task<InvoiceResult<InvoiceDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken);

		/// <summary>NoCompany, InvalidBuyer or InvalidContact on failure; a failure saves nothing and burns no number.</summary>
		Task<InvoiceResult<InvoiceDto>> CreateAsync(int companyId, int userId, InvoiceCreateDto request, CancellationToken cancellationToken);

		/// <summary>Replaces a draft. InvoiceNotFound, InvoiceStatusChanged, InvoiceChanged, Invalid, InvalidBuyer, InvalidContact or InvalidProduct on failure.</summary>
		Task<InvoiceResult<InvoiceDto>> UpdateAsync(int companyId, int userId, int id, InvoicePutDto request, CancellationToken cancellationToken);

		/// <summary>Draft to Issued, with the buyer snapshot and the due date.</summary>
		Task<InvoiceResult<InvoiceDto>> IssueAsync(int companyId, int userId, int id, InvoiceIssueDto request, CancellationToken cancellationToken);

		/// <summary>Draft or issued without valid payments to Void.</summary>
		Task<InvoiceResult<InvoiceDto>> VoidAsync(int companyId, int userId, int id, InvoiceReasonDto request, CancellationToken cancellationToken);

		/// <summary>Issued with a balance to Closed, writing the balance off.</summary>
		Task<InvoiceResult<InvoiceDto>> CloseAsync(int companyId, int userId, int id, InvoiceReasonDto request, CancellationToken cancellationToken);

		Task<InvoiceResult<InvoiceDto>> SetArchivedAsync(int companyId, int userId, int id, bool archived, CancellationToken cancellationToken);

		/// <summary>A new draft with the lines and settings of any invoice of the seller.</summary>
		Task<InvoiceResult<InvoiceDto>> DuplicateAsync(int companyId, int userId, int id, CancellationToken cancellationToken);

		/// <summary>Removes, applies or re-addresses the sales tax of a draft under state rules. InvoiceNotFound, InvoiceStatusChanged, InvoiceChanged, Invalid or SalesTaxCannotApply on failure.</summary>
		Task<InvoiceResult<InvoiceDto>> ChangeSalesTaxAsync(int companyId, int userId, int id, InvoiceTaxActionDto request, CancellationToken cancellationToken);

		/// <summary>The figures a save of the draft would give. Saves nothing.</summary>
		Task<InvoiceResult<InvoiceTaxPreviewResultDto>> PreviewSalesTaxAsync(int companyId, int id, InvoiceTaxPreviewDto request, CancellationToken cancellationToken);

		/// <summary>A draft with the one-time lines of an Open or Completed order. One invoice per order.</summary>
		Task<InvoiceResult<InvoiceDto>> CreateFromOrderAsync(int companyId, int userId, int orderId, CancellationToken cancellationToken);

		/// <summary>Called by signing, inside its transaction: the draft of the new sales order's one-time lines, with the signed figures. Nothing when there is nothing to pay.</summary>
		Task AddSignedOrderDraftAsync(int userId, BillingDocument order, DateOnly today, DateTime now, CancellationToken cancellationToken);

		/// <summary>
		/// Called by accepting a Sales quote, inside its transaction: the issued invoice of the quote's lines, rate and totals, with its Created and Issued entries. The customer needs no account;
		/// none is created.
		/// </summary>
		Task<BillingDocument> AddSalesInvoiceAsync(int userId, BillingDocument quote, DateOnly today, DateTime now, CancellationToken cancellationToken);

		/// <summary>A draft with the lines, contact and company of a completed customer job. JobNotFound, JobStep, JobHasInvoice, InvalidBuyer or Invalid on failure.</summary>
		Task<InvoiceResult<InvoiceDto>> CreateFromJobAsync(int companyId, int userId, int jobId, bool confirmAnother, CancellationToken cancellationToken);

		/// <summary>Up to 20 jobs that can be invoiced, highest number first.</summary>
		Task<InvoiceableJobListDto> InvoiceableJobsAsync(int companyId, string? search, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The invoices of a seller company. An invoice is a document of type Invoice with its own copy of the lines. Every action that changes money or status is one guarded statement
	/// (the row lock makes a parallel action wait and re-check), writes its activity entry in the same transaction, and answers 409 when the guard matches nothing.
	/// Create from order takes <c>SELECT ... FOR UPDATE</c> on the order row (item 13's one lock style) and has the unique source-order index as the backstop. Nothing runs outside a request.
	/// </summary>
	public sealed partial class InvoicesService : IInvoicesService
	{
		public InvoicesService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mNumbers = numbers;
			mTime = time;
		}

		private IQueryable<BillingDocument> Documents() => mRepository.GetQueryable<BillingDocument>();

		private IQueryable<BillingDocument> Invoices(int companyId) => mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Invoice);

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);

		public async Task<InvoiceSettingsDto> GetSettingsAsync(int companyId, CancellationToken cancellationToken)
		{
			var (rate, isSet) = await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken);
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var methods = await mRepository.GetQueryable<BillingPaymentMethod>(m => m.Id != BillingPaymentMethod.AccountCredit && m.Id != BillingPaymentMethod.Return).AsNoTracking().OrderBy(m => m.Id).Select(m => new OrderLookupItemDto { Id = m.Id, Name = m.Name }).ToListAsync(cancellationToken);
			var terms = await mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking().OrderBy(m => m.Id).Select(m => new OrderLookupItemDto { Id = m.Id, Name = m.Name }).ToListAsync(cancellationToken);
			return new InvoiceSettingsDto { Today = CompanyToday.In(zone, mTime.GetUtcNow(), out _), TimeZoneId = zone, TaxRate = rate, TaxRateIsSet = isSet, UsesStateRules = await InvoiceTaxes.StartedAsync(mRepository, companyId, cancellationToken), PaymentMethods = methods, PaymentTerms = terms };
		}

		private sealed class ListRow
		{
			public int Id { get; set; }
			public string Number { get; set; } = default!;
			public short StatusId { get; set; }
			public int BuyerCompanyId { get; set; }
			public string BuyerName { get; set; } = default!;
			public int? SourceOrderId { get; set; }
			public string? SourceOrderNumber { get; set; }
			public DateOnly? BilledMonth { get; set; }
			public int? JobId { get; set; }
			public int? JobNumber { get; set; }
			public bool IsSales { get; set; }
			public string? QuoteNumber { get; set; }
			public DateOnly IssueDate { get; set; }
			public DateOnly? DueDate { get; set; }
			public decimal Total { get; set; }
			public decimal PaidAmount { get; set; }
			public decimal WrittenOffAmount { get; set; }
			public bool IsArchived { get; set; }
		}

		public async Task<InvoiceListDto> ListAsync(int companyId, InvoiceListQuery query, CancellationToken cancellationToken)
		{
			var page = query.Page;
			var pageSize = query.PageSize;
			// Query 1: the zone.
			var today = await TodayAsync(companyId, cancellationToken);
			var anyStatus = Rows(companyId, query);
			// The payments of the "paid this month" figure (dated in the seller's current month); the filter "paid-month" lists the invoices they are on.
			var payments = PaidThisMonth(companyId, query.JobsOnly, today);
			var rows = WithStatus(anyStatus, query.Status, today, payments);
			var ordered = Ordered(rows, query);

			// Query 2: how many match, with the figures of the matching rows (item 16: count, billed, outstanding, past due in one aggregate). Query 3: the page.
			var filtered = await FiguresAsync(rows, today, cancellationToken);
			var total = filtered.Invoices;
			var beforeStatus = (query.Status ?? InvoiceRules.FilterAll) == InvoiceRules.FilterAll ? filtered : await FiguresAsync(anyStatus, today, cancellationToken);
			var found = total == 0 ? [] : await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

			// Query 4: the KPI figures, one aggregate over the open invoices.
			var openInvoices = BillingBalanceReader.Open(Documents().AsNoTracking(), companyId);
			if (query.JobsOnly) openInvoices = openInvoices.Where(d => d.ContextId == BillingDocumentContext.Job);
			var open = await openInvoices.GroupBy(d => 1).Select(g => new
			{
				Outstanding = g.Sum(d => d.Total - d.PaidAmount - d.WrittenOffAmount),
				Count = g.Count(),
				PastCount = g.Count(d => d.DueDate < today),
				PastAmount = g.Sum(d => d.DueDate < today ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
			}).FirstOrDefaultAsync(cancellationToken);

			// Query 5: paid this month.
			var paid = await payments
				.GroupBy(p => 1).Select(g => new { Amount = g.Sum(p => p.Amount), Count = g.Count() }).FirstOrDefaultAsync(cancellationToken);

			return new InvoiceListDto
			{
				Items = found.Select(r => new InvoiceListItemDto
				{
					Id = r.Id, Number = r.Number, StatusId = r.StatusId, ShownStatus = DocumentRules.ShownStatus(r.StatusId, r.Total, r.PaidAmount, r.WrittenOffAmount, r.DueDate, today),
					BuyerCompanyId = r.BuyerCompanyId, BuyerName = r.BuyerName, SourceKind = SourceKindOf(r.SourceOrderId, r.BilledMonth, r.JobId, r.IsSales), QuoteNumber = r.QuoteNumber, SourceOrderId = r.SourceOrderId, SourceOrderNumber = r.SourceOrderNumber, JobId = r.JobId, JobNumber = r.JobNumber,
					BilledMonth = r.BilledMonth, IssueDate = IssueDateOf(r.StatusId, r.IssueDate, r.DueDate), DueDate = r.DueDate, Total = r.Total,
					Balance = DocumentRules.BalanceOf(r.StatusId, r.Total, r.PaidAmount, r.WrittenOffAmount), DaysPastDue = DaysPastDue(r.StatusId, r.Total, r.PaidAmount, r.WrittenOffAmount, r.DueDate, today), IsArchived = r.IsArchived,
				}).ToList(),
				TotalMatching = total, Page = page, PageSize = pageSize, Today = today,
				Summary = new InvoiceSummaryDto
				{
					TotalOutstanding = open?.Outstanding ?? 0m, OpenCount = open?.Count ?? 0, PastDueCount = open?.PastCount ?? 0, PastDueAmount = open?.PastAmount ?? 0m,
					PaidThisMonthAmount = paid?.Amount ?? 0m, PaidThisMonthCount = paid?.Count ?? 0,
				},
				Filtered = filtered,
				BeforeStatus = beforeStatus,
			};
		}

		/// <summary>The rows of every filter of the list but the status: what the status tiles are counted over. The list and its export share this, the status filter and the sort.</summary>
		private IQueryable<ListRow> Rows(int companyId, InvoiceListQuery query)
		{
			var orders = mRepository.GetQueryable<BillingDocument>(o => o.DocumentTypeId == BillingDocumentType.Order).AsNoTracking();
			var jobs = mRepository.GetQueryable<Job>(j => j.CompanyId == companyId).AsNoTracking();
			var rows =
				from d in Invoices(companyId).Where(d => !query.JobsOnly || d.ContextId == BillingDocumentContext.Job).AsNoTracking()
				join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
				join o0 in orders on d.SourceOrderId equals (int?)o0.Id into os
				from o in os.DefaultIfEmpty()
				join j0 in jobs on (d.ContextId == BillingDocumentContext.Job ? d.SourceId : null) equals (int?)j0.Id into js
				from j in js.DefaultIfEmpty()
				join si0 in mRepository.GetQueryable<SalesDocumentInfo>().AsNoTracking() on d.Id equals si0.DocumentId into sis
				from si in sis.DefaultIfEmpty()
				join sq0 in Documents().AsNoTracking() on si.QuoteId equals (int?)sq0.Id into sqs
				from sq in sqs.DefaultIfEmpty()
				select new ListRow
				{
					Id = d.Id, Number = d.Number, StatusId = d.StatusId, BuyerCompanyId = d.BuyerCompanyId, BuyerName = d.BuyerName ?? c.Name, SourceOrderId = d.SourceOrderId, SourceOrderNumber = o == null ? null : o.Number,
					BilledMonth = d.BilledMonth, JobId = j == null ? null : (int?)j.Id, JobNumber = j == null ? null : (int?)j.Number, IsSales = d.ContextId == BillingDocumentContext.Sales, QuoteNumber = sq == null ? null : sq.Number, IssueDate = d.IssueDate, DueDate = d.DueDate, Total = d.Total, PaidAmount = d.PaidAmount, WrittenOffAmount = d.WrittenOffAmount, IsArchived = d.IsArchived,
				};
			if (!query.Archived) rows = rows.Where(r => !r.IsArchived);
			if (query.Kind == InvoiceRules.KindOneTime) rows = rows.Where(r => r.BilledMonth == null);
			else if (query.Kind == InvoiceRules.KindMonthly) rows = rows.Where(r => r.BilledMonth != null);
			if (query.BuyerCompanyId != null) rows = rows.Where(r => r.BuyerCompanyId == query.BuyerCompanyId);
			if (query.Month is { } month && month.Year is >= 2000 and <= 2100)
			{
				var from = DocumentRules.FirstOfMonth(month);
				var before = from.AddMonths(1);
				rows = rows.Where(r => r.IssueDate >= from && r.IssueDate < before);
			}
			var term = InvoiceRules.Normalize(query.Search)?.ToLowerInvariant();
			if (term != null) rows = rows.Where(r => r.Number.ToLower().Contains(term) || r.BuyerName.ToLower().Contains(term) || (r.SourceOrderNumber != null && r.SourceOrderNumber.ToLower().Contains(term))
				|| (r.JobNumber != null && ("job-" + r.JobNumber.ToString()).Contains(term)) || (r.QuoteNumber != null && r.QuoteNumber.ToLower().Contains(term)));
			return rows;
		}

		private static IQueryable<ListRow> WithStatus(IQueryable<ListRow> rows, string? status, DateOnly today, IQueryable<BillingPayment> payments)
		{
			var issued = BillingDocumentStatus.Issued;
			return (status ?? InvoiceRules.FilterAll) switch
			{
				"draft" => rows.Where(r => r.StatusId == BillingDocumentStatus.Draft),
				"unpaid" => rows.Where(r => r.StatusId == issued && r.PaidAmount + r.WrittenOffAmount < r.Total),
				"open" => rows.Where(r => r.StatusId == issued && r.PaidAmount == 0 && r.DueDate >= today),
				"partial" => rows.Where(r => r.StatusId == issued && r.PaidAmount > 0 && r.PaidAmount + r.WrittenOffAmount < r.Total && r.DueDate >= today),
				"past-due" => rows.Where(r => r.StatusId == issued && r.PaidAmount + r.WrittenOffAmount < r.Total && r.DueDate < today),
				"paid" => rows.Where(r => r.StatusId == issued && r.PaidAmount + r.WrittenOffAmount >= r.Total),
				"void" => rows.Where(r => r.StatusId == BillingDocumentStatus.Void),
				"closed" => rows.Where(r => r.StatusId == BillingDocumentStatus.Closed),
				InvoiceRules.FilterPaidMonth => rows.Where(r => payments.Any(p => p.InvoiceId == r.Id)),
				_ => rows,
			};
		}

		private static IQueryable<ListRow> Ordered(IQueryable<ListRow> rows, InvoiceListQuery query)
		{
			var desc = query.Descending;
			var ordered = (query.Sort ?? InvoiceRules.SortDate) switch
			{
				InvoiceRules.SortDue => desc ? rows.OrderByDescending(r => r.DueDate) : rows.OrderBy(r => r.DueDate),
				InvoiceRules.SortAmount => desc ? rows.OrderByDescending(r => r.Total) : rows.OrderBy(r => r.Total),
				InvoiceRules.SortCustomer => desc ? rows.OrderByDescending(r => r.BuyerName) : rows.OrderBy(r => r.BuyerName),
				_ => desc ? rows.OrderByDescending(r => r.IssueDate) : rows.OrderBy(r => r.IssueDate),
			};
			ordered = desc ? ordered.ThenByDescending(r => r.Id) : ordered.ThenBy(r => r.Id);
			return ordered;
		}

		/// <summary>The payments of the current month (no account credit): the "paid this month" figure and filter.</summary>
		private IQueryable<BillingPayment> PaidThisMonth(int companyId, bool jobsOnly, DateOnly today)
		{
			var monthStart = DocumentRules.FirstOfMonth(today);
			var monthEnd = monthStart.AddMonths(1);
			var payments = mRepository.GetQueryable<BillingPayment>(p => p.SellerCompanyId == companyId && !p.IsVoid && p.MethodId != BillingPaymentMethod.AccountCredit && p.MethodId != BillingPaymentMethod.Return && p.PaymentDate >= monthStart && p.PaymentDate < monthEnd).AsNoTracking();
			if (jobsOnly)
			{
				var jobInvoices = JobBilling.Invoices(mRepository, companyId).Select(d => d.Id);
				payments = payments.Where(p => jobInvoices.Contains(p.InvoiceId));
			}
			return payments;
		}

		public async Task<(byte[] Content, string FileName)> ExportAsync(int companyId, InvoiceListQuery query, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var found = await Ordered(WithStatus(Rows(companyId, query), query.Status, today, PaidThisMonth(companyId, query.JobsOnly, today)), query).ToListAsync(cancellationToken);
			var csv = new StringBuilder("Invoice,Order,Customer,Issued,Due,Status,Amount,Paid,Balance\r\n");
			foreach (var r in found)
				csv.Append(string.Join(',', PurchaseRules.CsvField(r.Number), PurchaseRules.CsvField(r.SourceOrderNumber), PurchaseRules.CsvField(r.BuyerName),
					PurchaseRules.CsvDate(IssueDateOf(r.StatusId, r.IssueDate, r.DueDate)), PurchaseRules.CsvDate(r.DueDate), StatusLabel(DocumentRules.ShownStatus(r.StatusId, r.Total, r.PaidAmount, r.WrittenOffAmount, r.DueDate, today)),
					PurchaseRules.CsvMoney(r.Total), PurchaseRules.CsvMoney(r.PaidAmount), PurchaseRules.CsvMoney(DocumentRules.BalanceOf(r.StatusId, r.Total, r.PaidAmount, r.WrittenOffAmount)))).Append("\r\n");
			return (new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), $"invoices-{today:yyyy-MM-dd}.csv");
		}

		/// <summary>"past-due" as the table shows it: "Past due".</summary>
		private static string StatusLabel(string shown) => shown.Length == 0 ? shown : char.ToUpperInvariant(shown[0]) + shown[1..].Replace('-', ' ');

		private static async Task<InvoiceFilteredSummaryDto> FiguresAsync(IQueryable<ListRow> rows, DateOnly today, CancellationToken cancellationToken)
		{
			var issued = BillingDocumentStatus.Issued;
			var found = await rows.GroupBy(r => 1).Select(g => new
			{
				Count = g.Count(),
				Billed = g.Sum(r => r.StatusId == issued || r.StatusId == BillingDocumentStatus.Closed ? r.Total : 0m),
				Outstanding = g.Sum(r => r.StatusId == issued ? r.Total - r.PaidAmount - r.WrittenOffAmount : 0m),
				PastDue = g.Sum(r => r.StatusId == issued && r.DueDate < today ? r.Total - r.PaidAmount - r.WrittenOffAmount : 0m),
			}).FirstOrDefaultAsync(cancellationToken);
			return new InvoiceFilteredSummaryDto { Invoices = found?.Count ?? 0, Billed = found?.Billed ?? 0m, Outstanding = found?.Outstanding ?? 0m, PastDue = found?.PastDue ?? 0m };
		}

		private static string SourceKindOf(int? sourceOrderId, DateOnly? billedMonth, int? jobId, bool isSales) =>
			isSales ? "sales" : sourceOrderId != null ? "order" : billedMonth != null ? "recurring" : jobId != null ? "job" : "manual";

		/// <summary>A draft has no issue date yet (its IssueDate is its creation day); every issued, void-after-issue or closed invoice has one. A void draft has no due date either.</summary>
		private static DateOnly? IssueDateOf(short statusId, DateOnly issueDate, DateOnly? dueDate) =>
			statusId == BillingDocumentStatus.Draft || (statusId == BillingDocumentStatus.Void && dueDate == null) ? null : issueDate;

		private static int? DaysPastDue(short statusId, decimal total, decimal paid, decimal writtenOff, DateOnly? dueDate, DateOnly today) =>
			statusId == BillingDocumentStatus.Issued && total - paid - writtenOff > 0 && dueDate is { } due && due < today ? today.DayNumber - due.DayNumber : null;

		public async Task<InvoiceResult<InvoiceDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var dto = await ReadAsync(companyId, id, cancellationToken);
			return dto == null ? InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceNotFound) : InvoiceResult<InvoiceDto>.Ok(dto);
		}

		// ---------------------------------------------------------------- create, edit, duplicate

		private sealed record BuyerRow(bool TaxExempt, short PaymentTermId);

		/// <summary>The buyer's book row, when the company is in the seller's book and is neither suspended, archived, the seller nor the public company.</summary>
		private async Task<BuyerRow?> FindBuyerAsync(int sellerId, int buyerCompanyId, CancellationToken cancellationToken) =>
			await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == sellerId && a.CompanyId == buyerCompanyId).AsNoTracking()
				   join c in mRepository.GetQueryable<Company>(c => c.StatusId != CompanyStatus.Suspended && c.StatusId != CompanyStatus.Archived && c.Id != sellerId && c.Id != CompanyConsts.PublicCompanyId).AsNoTracking() on a.CompanyId equals c.Id
				   select new BuyerRow(a.TaxExempt, a.PaymentTermId)).FirstOrDefaultAsync(cancellationToken);

		/// <summary>An Active person of the buyer company in the seller's Contacts that the caller can see.</summary>
		private async Task<bool> ContactOkAsync(int sellerId, int userId, int buyerCompanyId, int contactUserId, CancellationToken cancellationToken) =>
			await (from l in mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == sellerId && l.ContactUserId == contactUserId && l.ContactCompanyId == buyerCompanyId && (l.OwnerUserId == null || l.OwnerUserId == userId)).AsNoTracking()
				   join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on l.ContactUserId equals u.Id
				   select l.ContactUserId).AnyAsync(cancellationToken);

		private sealed record ProductCopy(int Id, string Sku, string Name, string Unit);

		private async Task<Dictionary<int, ProductCopy>> FindProductsAsync(int companyId, IEnumerable<int> productIds, CancellationToken cancellationToken)
		{
			var ids = productIds.Distinct().ToList();
			if (ids.Count == 0) return [];
			return await mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId && ids.Contains(p.Id)).AsNoTracking()
				.Select(p => new ProductCopy(p.Id, p.Sku, p.Name, p.Unit)).ToDictionaryAsync(p => p.Id, cancellationToken);
		}

		private static BillingDocumentEvent NewEvent(int documentId, short typeId, int userId, DateTime now, int? paymentId = null, decimal? amount = null, string? note = null) =>
			new() { DocumentId = documentId, EventTypeId = typeId, UserId = userId, CreationDate = now, PaymentId = paymentId, Amount = amount, Note = note };

		public async Task<InvoiceResult<InvoiceDto>> CreateAsync(int companyId, int userId, InvoiceCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.NoCompany);
			// Everything that can fail is read before the transaction, so the counter lock is held only for the insert.
			var buyer = await FindBuyerAsync(companyId, request.BuyerCompanyId, cancellationToken);
			if (buyer == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvalidBuyer);
			if (!await ContactOkAsync(companyId, userId, request.BuyerCompanyId, request.BuyerContactUserId, cancellationToken)) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvalidContact);
			var (rate, _) = await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken);
			var today = await TodayAsync(companyId, cancellationToken);
			var now = mTime.GetUtcNow().UtcDateTime;
			var taxRate = buyer.TaxExempt ? 0m : rate;
			var totals = DocumentRules.Totals([new DocumentRules.MoneyLine(0m, false, "ea")], 0m, 0m, taxRate);

			var db = mRepository.DbContext;
			var savedId = 0;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				// The block may run again (execution strategy): the failed transaction, counter increment included, is rolled back, so it takes the same number.
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
				var doc = NewDraft(companyId, userId, now, today, number, request.BuyerCompanyId, request.BuyerContactUserId, taxRate, buyer.PaymentTermId, totals,
					[new BillingDocumentLine { Position = 1, Sku = "", Name = "", Unit = "ea", Quantity = 1m, UnitPrice = 0m, LineAmount = 0m, IsRecurring = false }]);
				mRepository.Create(doc);
				await mRepository.SaveAsync(cancellationToken);
				await TaxNewDraftAsync(doc, cancellationToken);
				mRepository.Create(NewEvent(doc.Id, BillingDocumentEventType.Created, userId, now));
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				savedId = doc.Id;
			});
			db.ChangeTracker.Clear();
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, savedId, cancellationToken))!);
		}

		private static BillingDocument NewDraft(int companyId, int userId, DateTime now, DateOnly today, string number, int buyerCompanyId, int? buyerContactUserId, decimal taxRate, short paymentTermId,
			DocumentRules.DocumentTotals totals, List<BillingDocumentLine> lines, decimal discountPercent = 0m, short? shippingMethodId = null, decimal shippingCost = 0m, string? shipTo = null,
			string? customerNote = null, string? internalNote = null, int? sourceOrderId = null, DateOnly? billedMonth = null) => new()
		{
			SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Invoice, ContextId = BillingDocumentContext.Platform, Number = number, StatusId = BillingDocumentStatus.Draft,
			BuyerCompanyId = buyerCompanyId, BuyerContactUserId = buyerContactUserId, IssueDate = today, ExpiryDate = null, TaxRate = taxRate,
			Subtotal = totals.Subtotal, TaxAmount = totals.TaxAmount, Total = totals.Total, RecurringMonthly = 0m, CustomerNote = customerNote, InternalNote = internalNote,
			CreatedByUserId = userId, CreationDate = now, DiscountPercent = discountPercent, DiscountAmount = totals.DiscountAmount, ShippingMethodId = shippingMethodId, ShippingCost = shippingCost, ShipToAddress = shipTo,
			PaymentTermId = paymentTermId, SourceOrderId = sourceOrderId, BilledMonth = billedMonth, Lines = lines,
		};

		public async Task<InvoiceResult<InvoiceDto>> UpdateAsync(int companyId, int userId, int id, InvoicePutDto request, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			IReadOnlyDictionary<string, string[]>? failureErrors = null;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					failure = InvoiceOutcome.Done;
					failureErrors = null;
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The 404 comes first, so another seller's invoice never answers 409; then status, then version.
					// The row is locked (FOR UPDATE, item 13's style): a parallel edit or issue waits for the winner's commit, then fails the status or version check.
					var invoiceType = BillingDocumentType.Invoice;
					var doc = (await db.Set<BillingDocument>().FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {invoiceType} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
					if (doc == null) { failure = InvoiceOutcome.InvoiceNotFound; return; }
					if (doc.StatusId != BillingDocumentStatus.Draft) { failure = InvoiceOutcome.InvoiceStatusChanged; return; }
					if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) { failure = InvoiceOutcome.InvoiceChanged; return; }

					var body = request.Lines!;
					var buyerChanged = request.BuyerCompanyId != doc.BuyerCompanyId;
					if (doc.ContextId == BillingDocumentContext.Job && (buyerChanged || request.BuyerContactUserId != doc.BuyerContactUserId))
					{
						failure = InvoiceOutcome.Invalid;
						failureErrors = new Dictionary<string, string[]> { [buyerChanged ? "BuyerCompanyId" : "BuyerContactUserId"] = ["The customer of an invoice made from a job cannot be changed."] };
						return;
					}
					if (buyerChanged && doc.ContextId == BillingDocumentContext.Sales)
					{
						failure = InvoiceOutcome.Invalid;
						failureErrors = new Dictionary<string, string[]> { ["BuyerCompanyId"] = ["The customer of a Sales invoice cannot be changed."] };
						return;
					}
					if (buyerChanged && (doc.SourceOrderId != null || doc.BilledMonth != null))
					{
						failure = InvoiceOutcome.Invalid;
						failureErrors = new Dictionary<string, string[]> { ["BuyerCompanyId"] = ["The customer of an invoice made from an order or by the recurring run cannot be changed."] };
						return;
					}
					if (buyerChanged || request.BuyerContactUserId != doc.BuyerContactUserId)
					{
						var buyer = buyerChanged ? await FindBuyerAsync(companyId, request.BuyerCompanyId, cancellationToken) : null;
						if (buyerChanged && buyer == null) { failure = InvoiceOutcome.InvalidBuyer; return; }
						if (!await ContactOkAsync(companyId, userId, request.BuyerCompanyId, request.BuyerContactUserId, cancellationToken)) { failure = InvoiceOutcome.InvalidContact; return; }
						doc.BuyerContactUserId = request.BuyerContactUserId;
						// A new buyer company copies the rate again: 0 when its account is exempt, else the seller's current rate.
						if (buyerChanged)
						{
							doc.TaxRate = buyer!.TaxExempt ? 0m : (await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken)).Rate;
							doc.BuyerCompanyId = request.BuyerCompanyId;
						}
					}

					var products = await FindProductsAsync(companyId, body.Where(l => l.ProductId != null).Select(l => l.ProductId!.Value), cancellationToken);
					var errors = new Dictionary<string, string[]>();
					for (var i = 0; i < body.Count; i++)
						if (body[i].ProductId is { } pid && !products.ContainsKey(pid)) errors[$"Lines[{i}].ProductId"] = ["Choose a product of your catalog."];
					if (errors.Count > 0) { failure = InvoiceOutcome.InvalidProduct; failureErrors = errors; return; }

					var amounts = body.Select(l => DocumentRules.LineAmount(l.Quantity, l.UnitPrice)).ToList();
					// A draft under state rules has a tax row. A draft from before the company started gets one when a new buyer would read the rate again.
					var taxConfig = await InvoiceTaxes.ConfigAsync(mRepository, companyId, cancellationToken);
					var taxRow = await InvoiceTaxes.RowAsync(mRepository, id, cancellationToken);
					var newTaxRow = taxRow == null && buyerChanged && taxConfig != null;
					if (newTaxRow) taxRow = InvoiceTaxes.NewRow();
					var totals = DocumentRules.Totals(amounts.Select(a => new DocumentRules.MoneyLine(a, false, "")).ToList(), request.DiscountPercent, request.ShippingCost, doc.TaxRate);
					// A sales order taxes only its taxable products; its invoice keeps that.
					if (taxRow == null && doc.SourceOrderId is { } sourceOrder && await SalesMarks.UntaxedProductsAsync(mRepository, sourceOrder, cancellationToken) is { Count: > 0 } untaxed)
						totals = SalesMarks.WithoutTaxOn(totals, amounts.Where((_, i) => body[i].ProductId is { } pid && untaxed.Contains(pid)).Sum(), request.DiscountPercent, request.ShippingCost, doc.TaxRate);
					doc.PaymentTermId = request.PaymentTermId;
					doc.DiscountPercent = request.DiscountPercent;
					doc.DiscountAmount = totals.DiscountAmount;
					doc.ShippingCost = request.ShippingCost;
					doc.Subtotal = totals.Subtotal; doc.TaxAmount = totals.TaxAmount; doc.Total = totals.Total;
					doc.CustomerNote = InvoiceRules.Normalize(request.CustomerNotes);
					doc.InternalNote = InvoiceRules.Normalize(request.InternalNotes);
					// A change of the lines alone must still update the document row, so its LatestUpdate (the trigger) moves.
					db.Entry(doc).Property(d => d.Total).IsModified = true;
					// An edited draft keeps its access fee lines recognisable: the body carries no SKU.
					var hadFee = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id && l.ProductId == null && l.Sku == AccountFee.Sku).AnyAsync(cancellationToken);
					// The position index is not deferrable, so the old lines go first (set-based), then the new ones are added.
					await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).ExecuteDeleteAsync(cancellationToken);
					var newLines = body.Select((l, i) =>
					{
						var product = l.ProductId is { } pid ? products[pid] : null;
						return new BillingDocumentLine
						{
							DocumentId = id, Position = i + 1, ProductId = l.ProductId, Sku = product?.Sku ?? (hadFee && InvoiceRules.Normalize(l.Name) == AccountFee.Name ? AccountFee.Sku : ""), Name = InvoiceRules.Normalize(l.Name) ?? product?.Name ?? "", Description = InvoiceRules.Normalize(l.Description),
							Unit = InvoiceRules.Normalize(l.Unit) ?? product?.Unit ?? "ea", Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = amounts[i], IsRecurring = false,
						};
					}).ToList();
					foreach (var line in newLines) mRepository.Create(line);
					if (taxRow != null && taxConfig != null)
					{
						if (buyerChanged)
						{
							taxRow.ChoiceId = BillingTaxChoice.Automatic;
							taxRow.ChosenState = taxRow.ChosenPlace = null;
							taxRow.IsQuoteSilent = false;
						}
						// Saving lines keeps the draft's rates; a new buyer reads state, place and rates again.
						await InvoiceTaxes.ApplyAsync(mRepository, taxConfig, doc, newLines, taxRow, buyerChanged, cancellationToken);
						if (newTaxRow)
						{
							taxRow.DocumentId = id;
							mRepository.Create(taxRow);
						}
					}
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
				});
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceChanged);
			}
			db.ChangeTracker.Clear();
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure, failureErrors);
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		public async Task<InvoiceResult<InvoiceDto>> DuplicateAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var source = await Invoices(companyId).Where(d => d.Id == id).AsNoTracking().Select(d => new
			{
				d.BuyerCompanyId, d.BuyerContactUserId, d.TaxRate, d.PaymentTermId, d.DiscountPercent, d.ShippingMethodId, d.ShippingCost, d.ShipToAddress, d.CustomerNote, d.InternalNote, d.ContextId, d.SourceId,
			}).FirstOrDefaultAsync(cancellationToken);
			if (source == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceNotFound);
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var today = await TodayAsync(companyId, cancellationToken);
			var now = mTime.GetUtcNow().UtcDateTime;
			var totals = DocumentRules.Totals(lines.Select(l => new DocumentRules.MoneyLine(l.LineAmount, false, l.Unit)).ToList(), source.DiscountPercent ?? 0m, source.ShippingCost ?? 0m, source.TaxRate);

			var db = mRepository.DbContext;
			var savedId = 0;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
				var doc = NewDraft(companyId, userId, now, today, number, source.BuyerCompanyId, source.BuyerContactUserId, source.TaxRate, source.PaymentTermId!.Value, totals, lines.Select(l => new BillingDocumentLine
				{
					Position = l.Position, ProductId = l.ProductId, Sku = l.Sku, Name = l.Name, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.LineAmount, IsRecurring = false,
				}).ToList(), source.DiscountPercent ?? 0m, source.ShippingMethodId, source.ShippingCost ?? 0m, source.ShipToAddress, source.CustomerNote, source.InternalNote);
				doc.ContextId = source.ContextId;
				doc.SourceId = source.SourceId;
				mRepository.Create(doc);
				await mRepository.SaveAsync(cancellationToken);
				await TaxNewDraftAsync(doc, cancellationToken);
				// A copy of a Sales invoice keeps its owner and opportunity, not the quote: one invoice per accepted quote.
				if (source.ContextId == BillingDocumentContext.Sales
					&& await mRepository.GetQueryable<SalesDocumentInfo>(i => i.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken) is { } sales)
					mRepository.Create(new SalesDocumentInfo { DocumentId = doc.Id, OwnerUserId = sales.OwnerUserId, OpportunityId = sales.OpportunityId });
				mRepository.Create(NewEvent(doc.Id, BillingDocumentEventType.Created, userId, now));
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				savedId = doc.Id;
			});
			db.ChangeTracker.Clear();
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, savedId, cancellationToken))!);
		}

		// ---------------------------------------------------------------- create from an order

		public async Task<InvoiceResult<InvoiceDto>> CreateFromOrderAsync(int companyId, int userId, int orderId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.NoCompany);
			var today = await TodayAsync(companyId, cancellationToken);
			var order = await mRepository.GetQueryable<BillingDocument>(d => d.Id == orderId && d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order).AsNoTracking()
				.FirstOrDefaultAsync(cancellationToken);
			if (order == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.OrderNotFound);
			if (order.StatusId == BillingDocumentStatus.Cancelled) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.OrderStatusChanged);
			var oneTime = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == orderId && !l.IsRecurring).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			if (oneTime.Count == 0) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.OrderNothingToInvoice);
			var now = mTime.GetUtcNow().UtcDateTime;
			var money = oneTime.Select(l => new DocumentRules.MoneyLine(l.LineAmount, false, l.Unit)).ToList();
			// A sales order's invoice takes the figures the customer signed: not every one-time line is taxed.
			var totals = await SalesMarks.IsSalesOrderAsync(mRepository, companyId, orderId, cancellationToken)
				? new DocumentRules.DocumentTotals(order.Subtotal, 0m, order.TaxAmount, order.Total, 0m)
				: DocumentRules.Totals(money, order.DiscountPercent ?? 0m, order.ShippingCost ?? 0m, order.TaxRate);

			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			var savedId = 0;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					failure = InvoiceOutcome.Done;
					savedId = 0;
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The order row is locked (SELECT ... FOR UPDATE, item 13's style) for the rest of the transaction: a parallel create waits here and then sees the invoice;
					// a parallel cancel or complete waits for our commit.
					var orderType = BillingDocumentType.Order;
					var locked = await db.Set<BillingDocument>().FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {orderId} AND \"SellerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {orderType} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
					if (locked.Count == 0) { failure = InvoiceOutcome.OrderNotFound; return; }
					if (locked[0].StatusId != BillingDocumentStatus.Open && locked[0].StatusId != BillingDocumentStatus.Completed) { failure = InvoiceOutcome.OrderStatusChanged; return; }
					// Seen after the lock, so a committed parallel create is found here without burning a number; the unique SourceOrderId index is the backstop.
					if (await Documents().AnyAsync(d => d.SourceOrderId == orderId, cancellationToken)) { failure = InvoiceOutcome.OrderAlreadyInvoiced; return; }
					var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
					var doc = OrderDraft(companyId, userId, now, today, number, order, oneTime, totals);
					mRepository.Create(doc);
					try { await mRepository.SaveAsync(cancellationToken); }
					catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && InvoiceRules.MapConstraint(pg) is { } mapped)
					{
						// The unique index on the source order decided it. Leaving the block without a commit rolls the number back too.
						db.ChangeTracker.Clear();
						failure = mapped;
						return;
					}
					await TaxSignedAsync(doc, locked[0], cancellationToken);
					mRepository.Create(NewEvent(doc.Id, BillingDocumentEventType.Created, userId, now));
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
					savedId = doc.Id;
				});
			}
			finally { db.ChangeTracker.Clear(); }
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure);
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, savedId, cancellationToken))!);
		}

		public async Task AddSignedOrderDraftAsync(int userId, BillingDocument order, DateOnly today, DateTime now, CancellationToken cancellationToken)
		{
			var orderId = order.Id;
			var oneTime = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == orderId && !l.IsRecurring).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			if (oneTime.Count == 0 || order.Total == 0) return;
			var number = await mNumbers.NextAsync(order.SellerCompanyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
			// The figures the customer signed.
			var doc = OrderDraft(order.SellerCompanyId, userId, now, today, number, order, oneTime, new DocumentRules.DocumentTotals(order.Subtotal, 0m, order.TaxAmount, order.Total, 0m));
			mRepository.Create(doc);
			await mRepository.SaveAsync(cancellationToken);
			await TaxSignedAsync(doc, order, cancellationToken);
			mRepository.Create(NewEvent(doc.Id, BillingDocumentEventType.Created, userId, now));
			await mRepository.SaveAsync(cancellationToken);
		}

		public async Task<BillingDocument> AddSalesInvoiceAsync(int userId, BillingDocument quote, DateOnly today, DateTime now, CancellationToken cancellationToken)
		{
			var companyId = quote.SellerCompanyId;
			var quoteId = quote.Id;
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == quoteId).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var term = await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId == quote.BuyerCompanyId).AsNoTracking()
				.Select(a => (short?)a.PaymentTermId).FirstOrDefaultAsync(cancellationToken) ?? BillingPaymentTerm.Net30;
			var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
			var doc = NewDraft(companyId, userId, now, today, number, quote.BuyerCompanyId, quote.BuyerContactUserId, quote.TaxRate, term,
				new DocumentRules.DocumentTotals(quote.Subtotal, 0m, quote.TaxAmount, quote.Total, 0m), lines.Select(l => new BillingDocumentLine
				{
					Position = l.Position, ProductId = l.ProductId, Sku = l.Sku, Name = l.Name, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.LineAmount, IsRecurring = false,
				}).ToList(), customerNote: quote.CustomerNote, internalNote: quote.InternalNote);
			doc.ContextId = BillingDocumentContext.Sales;
			// A signed quote without tax, of a company on state rules: the tax is worked out before the invoice may be issued.
			if (quote.TaxAmount == 0m && await InvoiceTaxes.ConfigAsync(mRepository, companyId, cancellationToken) is { } taxConfig)
			{
				mRepository.Create(doc);
				await mRepository.SaveAsync(cancellationToken);
				var row = InvoiceTaxes.NewRow(!quote.TaxLater);
				await InvoiceTaxes.ApplyAsync(mRepository, taxConfig, doc, doc.Lines, row, true, cancellationToken);
				row.DocumentId = doc.Id;
				mRepository.Create(row);
				// Nothing is issued without tax unnoticed: with no state, or a quote that did not mention tax, it stays a draft for a person.
				if (row.ReasonId == BillingTaxReason.StateUnknown || (row.IsQuoteSilent && row.ReasonId != BillingTaxReason.Exempt))
				{
					mRepository.Create(NewEvent(doc.Id, BillingDocumentEventType.Created, userId, now));
					await mRepository.SaveAsync(cancellationToken);
					return doc;
				}
			}
			// Issued at once, with the buyer copy of Issue.
			doc.StatusId = BillingDocumentStatus.Issued;
			doc.DueDate = DocumentRules.DueDate(today, term);
			doc.IssuedAt = now;
			doc.IssuedByUserId = userId;
			var company = await mRepository.GetQueryable<Company>(c => c.Id == quote.BuyerCompanyId).AsNoTracking().Select(c => c.Name).FirstAsync(cancellationToken);
			doc.BuyerName = InvoiceRules.Cut(company, InvoiceLimits.BuyerName) ?? company;
			(doc.BuyerContactName, doc.BuyerContactEmail, doc.BuyerAddress) = await BuyerCopyAsync(quote.BuyerCompanyId, quote.BuyerContactUserId, cancellationToken);
			if (doc.Id == 0) mRepository.Create(doc);
			await mRepository.SaveAsync(cancellationToken);
			mRepository.Create(NewEvent(doc.Id, BillingDocumentEventType.Created, userId, now));
			mRepository.Create(NewEvent(doc.Id, BillingDocumentEventType.Issued, userId, now));
			await mRepository.SaveAsync(cancellationToken);
			await TellIssuedAsync(companyId, doc.BuyerCompanyId, doc.Id, doc.Number, doc.Total, userId, now, cancellationToken);
			return doc;
		}

		private async Task TellIssuedAsync(int sellerId, int buyerId, int invoiceId, string number, decimal total, int userId, DateTime now, CancellationToken cancellationToken) =>
			await PageNotices.TellAsync(mRepository, NoticePage.BuyerInvoices, buyerId, userId, $"Invoice {number} issued",
				[$"From {await PageNotices.CompanyAsync(mRepository, sellerId, cancellationToken)}", PageNotices.Total(total)], NoticePage.BuyerInvoices.Record("open", invoiceId), now, cancellationToken);

		private static BillingDocument OrderDraft(int companyId, int userId, DateTime now, DateOnly today, string number, BillingDocument order, List<BillingDocumentLine> oneTime, DocumentRules.DocumentTotals totals)
		{
			var draft = NewDraft(companyId, userId, now, today, number, order.BuyerCompanyId, order.BuyerContactUserId, order.TaxRate, order.PaymentTermId!.Value, totals, oneTime.Select((l, i) => new BillingDocumentLine
			{
				Position = i + 1, ProductId = l.ProductId, Sku = l.Sku, Name = l.Name, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.LineAmount, IsRecurring = false,
			}).ToList(), order.DiscountPercent ?? 0m, order.ShippingMethodId, order.ShippingCost ?? 0m, order.ShipToAddress, order.CustomerNote, order.InternalNote, order.Id);
			draft.PurchaseOrderNumber = order.PurchaseOrderNumber;
			return draft;
		}


		// ---------------------------------------------------------------- create from a job

		private static string JobRefusal(Job job)
		{
			var name = $"JOB-{job.Number}";
			if (job.KindId != JobKind.Customer) return $"{name} is work for your company and is not invoiced.";
			return job.StepId switch
			{
				JobStep.OnHold => $"{name} is on hold. Complete it before you issue the invoice.",
				JobStep.ReturnVisit => $"{name} needs a return visit. Complete it before you issue the invoice.",
				JobStep.Cancelled => $"{name} is cancelled.",
				JobStep.Closed => $"{name} is closed.",
				_ => $"{name} is not completed yet. Complete it before you invoice it.",
			};
		}

		public async Task<InvoiceResult<InvoiceDto>> CreateFromJobAsync(int companyId, int userId, int jobId, bool confirmAnother, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var now = mTime.GetUtcNow().UtcDateTime;
			var db = mRepository.DbContext;
			InvoiceResult<InvoiceDto>? failed = null;
			var savedId = 0;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				failed = null;
				savedId = 0;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				InvoiceResult<InvoiceDto> Refuse(InvoiceOutcome outcome, string? message = null) => InvoiceResult<InvoiceDto>.Fail(outcome, message: message);

				// The job stays locked until the commit, so two creates at once see each other.
				var job = await JobBilling.LockAsync(mRepository, companyId, jobId, cancellationToken);
				if (job == null) { failed = Refuse(InvoiceOutcome.JobNotFound); return; }
				if (!JobBilling.CanInvoice(job.KindId, job.StepId)) { failed = Refuse(InvoiceOutcome.JobStep, JobRefusal(job)); return; }
				if (!confirmAnother)
				{
					var numbers = await JobBilling.Invoices(mRepository, companyId).Where(d => d.SourceId == jobId && d.StatusId != BillingDocumentStatus.Void)
						.OrderBy(d => d.Id).Select(d => d.Number).ToListAsync(cancellationToken);
					if (numbers.Count > 0) { failed = Refuse(InvoiceOutcome.JobHasInvoice, $"JOB-{job.Number} already has {string.Join(", ", numbers)}."); return; }
				}

				// The buyer need not be in the account book, and there is no rule for the public company (P6).
				var buyerCompanyId = job.ContactCompanyId ?? (await JobContacts.FindAsync(mRepository, companyId, userId, job.ContactUserId, cancellationToken))?.CompanyId;
				if (buyerCompanyId == null) { failed = Refuse(InvoiceOutcome.InvalidBuyer, "This contact has no company. Add it in Contacts first."); return; }
				if (buyerCompanyId == companyId) { failed = Refuse(InvoiceOutcome.InvalidBuyer, "This contact belongs to your own company, which is not invoiced."); return; }

				var jobLines = await mRepository.GetQueryable<JobLine>(l => l.JobId == jobId).AsNoTracking().OrderBy(l => l.Position).ThenBy(l => l.Id).ToListAsync(cancellationToken);
				var tooDear = jobLines.FirstOrDefault(l => l.Rate > QuoteLimits.MaxPrice);
				if (tooDear != null) { failed = Refuse(InvoiceOutcome.Invalid, $"The rate of \"{tooDear.Text}\" is above 1,000,000.00, the most an invoice line can hold. Change it on the job."); return; }
				var lines = jobLines.Select((l, i) => new BillingDocumentLine
				{
					Position = i + 1, Sku = "", Name = JobText.Cut(l.Text, ProductLimits.Name)!, Description = l.Text.Length > ProductLimits.Name ? l.Text : null, Unit = "",
					Quantity = l.Quantity, UnitPrice = l.Rate, LineAmount = DocumentRules.LineAmount(l.Quantity, l.Rate), IsRecurring = false,
				}).ToList();
				if (lines.Count == 0)
					lines.Add(new BillingDocumentLine { Position = 1, Sku = "", Name = JobText.Cut(job.Title, ProductLimits.Name)!, Unit = "", Quantity = 1m, UnitPrice = 0m, LineAmount = 0m, IsRecurring = false });

				var account = await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId == buyerCompanyId.Value).AsNoTracking()
					.Select(a => new BuyerRow(a.TaxExempt, a.PaymentTermId)).FirstOrDefaultAsync(cancellationToken);
				var taxRate = account?.TaxExempt == true ? 0m : (await BillingTaxReader.ReadAsync(mRepository, companyId, cancellationToken)).Rate;
				var totals = DocumentRules.Totals(lines.Select(l => new DocumentRules.MoneyLine(l.LineAmount, false, l.Unit)).ToList(), 0m, 0m, taxRate);

				var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Invoice, today.Year, cancellationToken);
				var doc = NewDraft(companyId, userId, now, today, number, buyerCompanyId.Value, job.ContactUserId, taxRate, account?.PaymentTermId ?? BillingPaymentTerm.Net30, totals, lines);
				doc.ContextId = BillingDocumentContext.Job;
				doc.SourceId = jobId;
				mRepository.Create(doc);
				await mRepository.SaveAsync(cancellationToken);
				await TaxNewDraftAsync(doc, cancellationToken);
				mRepository.Create(NewEvent(doc.Id, BillingDocumentEventType.Created, userId, now));
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				savedId = doc.Id;
			});
			db.ChangeTracker.Clear();
			return failed ?? InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, savedId, cancellationToken))!);
		}

		public async Task<InvoiceableJobListDto> InvoiceableJobsAsync(int companyId, string? search, CancellationToken cancellationToken)
		{
			const int limit = 20;
			var jobs = mRepository.GetQueryable<Job>(j => j.CompanyId == companyId && j.KindId == JobKind.Customer
				&& (j.StepId == JobStep.Completed || j.StepId == JobStep.Invoiced || j.StepId == JobStep.Paid)).AsNoTracking();
			if (JobText.Clean(search) is { } text)
			{
				var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				// "JOB-1001" or "1001" finds the job's number.
				var digits = text.StartsWith("JOB-", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
				var number = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
				jobs = jobs.Where(j => j.Number == number
					|| EF.Functions.ILike(EF.Functions.Collate(j.Title, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(j.ContactName, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(j.CompanyName!, "default"), like, "\\"));
			}
			var rows = await jobs.OrderByDescending(j => j.Number).Take(limit + 1)
				.Select(j => new InvoiceableJobDto { Id = j.Id, Number = j.Number, Title = j.Title, ContactName = j.ContactName, CompanyName = j.CompanyName, StepId = j.StepId }).ToListAsync(cancellationToken);
			return new InvoiceableJobListDto { Items = rows.Take(limit).ToList(), HasMore = rows.Count > limit };
		}

		// ---------------------------------------------------------------- issue, void, close, archive

		public async Task<InvoiceResult<InvoiceDto>> IssueAsync(int companyId, int userId, int id, InvoiceIssueDto request, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var doc = await Invoices(companyId).Where(d => d.Id == id).AsNoTracking().Select(d => new
			{
				d.StatusId, d.LatestUpdate, d.BuyerCompanyId, d.BuyerContactUserId, d.PaymentTermId, d.Total, d.ContextId, d.SourceId, d.Number, d.SourceOrderId,
			}).FirstOrDefaultAsync(cancellationToken);
			if (doc == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceNotFound);
			if (doc.StatusId != BillingDocumentStatus.Draft) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceStatusChanged);
			if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceChanged);
			var issueDate = request.IssueDate ?? today;
			if (issueDate > today) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.Invalid, new Dictionary<string, string[]> { ["IssueDate"] = ["IssueDate must not be after today."] });

			// D-3: at least one line, every line named, a total above 0 (a draft may hold the blank line, an invoice may not be issued with it).
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).Select(l => l.Name).ToListAsync(cancellationToken);
			var errors = new Dictionary<string, string[]>();
			if (lines.Count == 0) errors["Lines"] = ["An invoice needs at least one line."];
			for (var i = 0; i < lines.Count; i++) if (string.IsNullOrWhiteSpace(lines[i])) errors[$"Lines[{i}].Name"] = ["Every line needs a name."];
			if (doc.Total <= 0) errors["Total"] = ["The total must be above 0."];
			if (errors.Count > 0) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.Invalid, errors);
			// A change of the tax moves the version the guarded update below checks.
			if (await InvoiceTaxes.RowAsync(mRepository, id, cancellationToken) is { ReasonId: BillingTaxReason.StateUnknown, ChoiceId: BillingTaxChoice.Automatic })
				return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.SalesTaxStateUnknown);

			// The snapshot (O-4): the buyer company's name and what BuyerCopyAsync gives, each cut to its column so Issue never fails on length.
			var company = await mRepository.GetQueryable<Company>(c => c.Id == doc.BuyerCompanyId).AsNoTracking().Select(c => c.Name).FirstAsync(cancellationToken);
			var buyerName = InvoiceRules.Cut(company, InvoiceLimits.BuyerName) ?? company;
			var (contactName, contactEmail, address) = await BuyerCopyAsync(doc.BuyerCompanyId, doc.BuyerContactUserId, cancellationToken);
			var dueDate = DocumentRules.DueDate(issueDate, doc.PaymentTermId!.Value);
			var now = mTime.GetUtcNow().UtcDateTime;
			var readVersion = doc.LatestUpdate;

			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			string? refusal = null;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				failure = InvoiceOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// One guarded UPDATE: still a draft and still the version that was read. An edit and an issue at once have one winner, and what is issued is what the user saw.
				var rows = await Invoices(companyId).Where(d => d.Id == id && d.StatusId == BillingDocumentStatus.Draft && d.LatestUpdate == readVersion)
					.ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, BillingDocumentStatus.Issued).SetProperty(d => d.IssueDate, issueDate).SetProperty(d => d.DueDate, (DateOnly?)dueDate)
						.SetProperty(d => d.IssuedAt, (DateTime?)now).SetProperty(d => d.IssuedByUserId, (int?)userId).SetProperty(d => d.BuyerName, buyerName).SetProperty(d => d.BuyerAddress, address)
						.SetProperty(d => d.BuyerContactName, contactName).SetProperty(d => d.BuyerContactEmail, contactEmail), cancellationToken);
				if (rows != 1)
				{
					failure = await Invoices(companyId).AnyAsync(d => d.Id == id && d.StatusId == BillingDocumentStatus.Draft, cancellationToken) ? InvoiceOutcome.InvoiceChanged : InvoiceOutcome.InvoiceStatusChanged;
					return;
				}
				// Lock order: the invoice (the update above), then the job. Leaving without a commit takes the issue back.
				if (doc.ContextId == BillingDocumentContext.Job)
				{
					var job = await JobBilling.LockAsync(mRepository, companyId, doc.SourceId!.Value, cancellationToken);
					if (job == null) { failure = InvoiceOutcome.JobNotFound; return; }
					if (!JobBilling.CanInvoice(job.KindId, job.StepId))
					{
						failure = InvoiceOutcome.JobStep;
						refusal = JobRefusal(job);
						return;
					}
					await JobBilling.SettleAsync(mRepository, job, userId, now, $"Invoice {doc.Number} issued", cancellationToken);
				}
				mRepository.Create(NewEvent(id, BillingDocumentEventType.Issued, userId, now));
				if (doc.SourceOrderId is { } sourceOrder)
					await SalesMarks.UseCreditAsync(mRepository, mNumbers, companyId, sourceOrder, id, userId, issueDate, today, now, cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				await TellIssuedAsync(companyId, doc.BuyerCompanyId, id, doc.Number, doc.Total, userId, now, cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure, message: refusal);
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		public async Task<InvoiceResult<InvoiceDto>> VoidAsync(int companyId, int userId, int id, InvoiceReasonDto request, CancellationToken cancellationToken)
		{
			var doc = await Invoices(companyId).Where(d => d.Id == id).AsNoTracking().Select(d => new { d.ContextId, d.SourceId, d.Number, d.SourceOrderId }).FirstOrDefaultAsync(cancellationToken);
			if (doc == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceNotFound);
			var reason = InvoiceRules.Normalize(request.Reason)!;
			var now = mTime.GetUtcNow().UtcDateTime;
			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				failure = InvoiceOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// One guarded UPDATE: a draft or an issued invoice that has no valid payment.
				var rows = await Invoices(companyId).Where(d => d.Id == id && (d.StatusId == BillingDocumentStatus.Draft || d.StatusId == BillingDocumentStatus.Issued) && d.PaidAmount == 0)
					.ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, BillingDocumentStatus.Void).SetProperty(d => d.ClosedAt, (DateTime?)now).SetProperty(d => d.ClosedByUserId, (int?)userId).SetProperty(d => d.CancelReason, reason), cancellationToken);
				if (rows != 1)
				{
					var status = await Invoices(companyId).Where(d => d.Id == id).Select(d => d.StatusId).FirstAsync(cancellationToken);
					failure = status == BillingDocumentStatus.Draft || status == BillingDocumentStatus.Issued ? InvoiceOutcome.InvoiceHasPayments : InvoiceOutcome.InvoiceStatusChanged;
					return;
				}
				if (doc.SourceOrderId is { } sourceOrder) await SalesMarks.ReleaseSetAsideAsync(mRepository, companyId, sourceOrder, now, cancellationToken);
				// A voided recurring invoice frees its months and first days: the next run bills them again (D-1).
				await FreeRecurringAsync(id, cancellationToken);
				mRepository.Create(NewEvent(id, BillingDocumentEventType.Voided, userId, now, note: reason));
				// The other invoices are read after the job lock, so two voids at once end right.
				if (doc.ContextId == BillingDocumentContext.Job && await JobBilling.LockAsync(mRepository, companyId, doc.SourceId!.Value, cancellationToken) is { } job)
					await JobBilling.SettleAsync(mRepository, job, userId, now, $"Invoice {doc.Number} voided", cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure);
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		/// <summary>Removes what an invoice claims of recurring charges, with the charges locked in Id order so that a run cannot cross it.</summary>
		private async Task FreeRecurringAsync(int invoiceId, CancellationToken cancellationToken)
		{
			var firstDays = await mRepository.GetQueryable<BillingRecurringFirstDays>(f => f.InvoiceId == invoiceId).Select(f => f.ChargeId).ToListAsync(cancellationToken);
			var chargeIds = (await mRepository.GetQueryable<BillingRecurringChargeMonth>(m => m.InvoiceId == invoiceId).Select(m => m.ChargeId).ToListAsync(cancellationToken))
				.Concat(firstDays).Distinct().Order().ToArray();
			if (chargeIds.Length == 0) return;
			var charges = await mRepository.DbContext.Set<BillingRecurringCharge>().FromSql($"SELECT * FROM bill_recurring_charge WHERE \"Id\" = ANY({chargeIds}) ORDER BY \"Id\" FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
			await mRepository.GetQueryable<BillingRecurringChargeMonth>(m => m.InvoiceId == invoiceId).ExecuteDeleteAsync(cancellationToken);
			if (firstDays.Count == 0) return;
			await mRepository.GetQueryable<BillingRecurringFirstDays>(f => f.InvoiceId == invoiceId).ExecuteDeleteAsync(cancellationToken);
			var lineIds = charges.Where(c => firstDays.Contains(c.Id)).Select(c => c.OrderLineId).ToList();
			await mRepository.GetQueryable<BillingOrderLineProgress>(p => lineIds.Contains(p.LineId)).ExecuteUpdateAsync(s => s.SetProperty(p => p.FirstDaysBilled, false), cancellationToken);
		}

		public async Task<InvoiceResult<InvoiceDto>> CloseAsync(int companyId, int userId, int id, InvoiceReasonDto request, CancellationToken cancellationToken)
		{
			var doc = await Invoices(companyId).Where(d => d.Id == id).AsNoTracking().Select(d => new { d.ContextId, d.SourceId, d.Number }).FirstOrDefaultAsync(cancellationToken);
			if (doc == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceNotFound);
			var reason = InvoiceRules.Normalize(request.Reason)!;
			var now = mTime.GetUtcNow().UtcDateTime;
			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				failure = InvoiceOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// One guarded UPDATE: issued with a balance. The write-off is the balance at that moment, so a payment racing the close either lands first (and shrinks it) or fails against the closed invoice.
				var rows = await Invoices(companyId).Where(d => d.Id == id && d.StatusId == BillingDocumentStatus.Issued && d.Total - d.PaidAmount - d.WrittenOffAmount > 0)
					.ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, BillingDocumentStatus.Closed).SetProperty(d => d.WrittenOffAmount, d => d.Total - d.PaidAmount)
						.SetProperty(d => d.ClosedAt, (DateTime?)now).SetProperty(d => d.ClosedByUserId, (int?)userId).SetProperty(d => d.CancelReason, reason), cancellationToken);
				if (rows != 1) { failure = InvoiceOutcome.InvoiceStatusChanged; return; }
				var writtenOff = await Invoices(companyId).Where(d => d.Id == id).Select(d => d.WrittenOffAmount).FirstAsync(cancellationToken);
				mRepository.Create(NewEvent(id, BillingDocumentEventType.Closed, userId, now, amount: writtenOff, note: reason));
				if (doc.ContextId == BillingDocumentContext.Job && await JobBilling.LockAsync(mRepository, companyId, doc.SourceId!.Value, cancellationToken) is { } job)
					await JobBilling.SettleAsync(mRepository, job, userId, now, $"Invoice {doc.Number} written off", cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure);
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		public async Task<InvoiceResult<InvoiceDto>> SetArchivedAsync(int companyId, int userId, int id, bool archived, CancellationToken cancellationToken)
		{
			if (!await Invoices(companyId).AnyAsync(d => d.Id == id, cancellationToken)) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceNotFound);
			var now = mTime.GetUtcNow().UtcDateTime;
			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				failure = InvoiceOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var rows = await Invoices(companyId).Where(d => d.Id == id && d.IsArchived != archived).ExecuteUpdateAsync(s => s.SetProperty(d => d.IsArchived, archived), cancellationToken);
				if (rows != 1) { failure = InvoiceOutcome.InvoiceStatusChanged; return; }
				mRepository.Create(NewEvent(id, archived ? BillingDocumentEventType.Archived : BillingDocumentEventType.Unarchived, userId, now));
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure);
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		// ---------------------------------------------------------------- the buyer's copy

		/// <summary>
		/// The contact and address an invoice of the buyer gets: what Issue stores and what a draft shows before it. The person the seller chose wins over the buyer's billing contact; the billing
		/// contact's address wins over the first billing location (by id). Without a billing contact row: the chosen person and the location.
		/// </summary>
		private async Task<(string? Name, string? Email, string? Address)> BuyerCopyAsync(int buyerCompanyId, int? contactUserId, CancellationToken cancellationToken)
		{
			var billing = await BuyerContactReader.ReadAsync(mRepository, buyerCompanyId, cancellationToken);
			var person = contactUserId == null ? null : await (from u in mRepository.GetQueryable<User>(u => u.Id == contactUserId).AsNoTracking()
				join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
				from i in infos.DefaultIfEmpty()
				select new { u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).FirstOrDefaultAsync(cancellationToken);
			var address = billing?.Address;
			if (address == null)
			{
				var location = await mRepository.GetQueryable<CompanyLocation>(l => l.CompanyId == buyerCompanyId && l.IsBilling).AsNoTracking().OrderBy(l => l.Id).Select(l => new { l.Street, l.City, l.State, l.Zip }).FirstOrDefaultAsync(cancellationToken);
				address = location == null ? null : InvoiceRules.Address(location.Street, location.City, location.State, location.Zip);
			}
			var name = person == null ? billing?.Name : QuoteRules.PersonName(person.InfoFirst, person.InfoLast, person.DisplayName, person.FirstName, person.LastName, person.UserName);
			var email = person == null ? billing?.Email : person.Email;
			return (InvoiceRules.Cut(name, InvoiceLimits.BuyerContactName), InvoiceRules.Cut(email, InvoiceLimits.BuyerContactEmail), InvoiceRules.Cut(address, InvoiceLimits.BuyerAddress));
		}

		// ---------------------------------------------------------------- read one

		private static string Name(string? infoFirst, string? infoLast, string? display, string? first, string? last, string? userName) => QuoteRules.PersonName(infoFirst, infoLast, display, first, last, userName);

		/// <summary>Five queries: the zone; the header with every name; the lines; the payments with method and creator; the events with type, user and payment number. A draft adds the reads of <see cref="BuyerCopyAsync"/>. Null when there is no such invoice of this seller.</summary>
		private async Task<InvoiceDto?> ReadAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var orders = mRepository.GetQueryable<BillingDocument>(o => o.DocumentTypeId == BillingDocumentType.Order).AsNoTracking();
			var users = mRepository.GetQueryable<User>().AsNoTracking();
			var infos = mRepository.GetQueryable<UserInfo>().AsNoTracking();
			var h = await (from d in Invoices(companyId).Where(d => d.Id == id).AsNoTracking()
						   join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
						   join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
						   join t in mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking() on d.PaymentTermId equals (short?)t.Id
						   join m0 in mRepository.GetQueryable<BillingShippingMethod>().AsNoTracking() on d.ShippingMethodId equals (short?)m0.Id into methods
						   from m in methods.DefaultIfEmpty()
						   join o0 in orders on d.SourceOrderId equals (int?)o0.Id into os
						   from o in os.DefaultIfEmpty()
						   join is0 in users on d.IssuedByUserId equals (int?)is0.Id into iss
						   from isu in iss.DefaultIfEmpty()
						   join isi0 in infos on d.IssuedByUserId equals (int?)isi0.UserId into isis
						   from isi in isis.DefaultIfEmpty()
						   join cl0 in users on d.ClosedByUserId equals (int?)cl0.Id into cls
						   from clu in cls.DefaultIfEmpty()
						   join cli0 in infos on d.ClosedByUserId equals (int?)cli0.UserId into clis
						   from cli in clis.DefaultIfEmpty()
						   select new
						   {
							   Doc = d, SellerName = s.Name, LiveName = c.Name, TermName = t.Name, MethodName = m == null ? null : m.Name, OrderNumber = o == null ? null : o.Number,
							   HasIssuer = isu != null, IssuerDisplay = isu == null ? null : isu.DisplayName, IssuerFirst = isu == null ? null : isu.FirstName, IssuerLast = isu == null ? null : isu.LastName, IssuerUserName = isu == null ? null : isu.UserName,
							   IssuerInfoFirst = isi == null ? null : isi.FirstName, IssuerInfoLast = isi == null ? null : isi.LastName,
							   HasCloser = clu != null, CloserDisplay = clu == null ? null : clu.DisplayName, CloserFirst = clu == null ? null : clu.FirstName, CloserLast = clu == null ? null : clu.LastName, CloserUserName = clu == null ? null : clu.UserName,
							   CloserInfoFirst = cli == null ? null : cli.FirstName, CloserInfoLast = cli == null ? null : cli.LastName,
						   }).SingleOrDefaultAsync(cancellationToken);
			if (h == null) return null;
			var d0 = h.Doc;
			var jobRow = d0.ContextId != BillingDocumentContext.Job ? null
				: await mRepository.GetQueryable<Job>(j => j.CompanyId == companyId && j.Id == d0.SourceId).AsNoTracking().Select(j => new { j.Id, j.Number }).SingleOrDefaultAsync(cancellationToken);
			var isSales = d0.ContextId == BillingDocumentContext.Sales;
			var quoteNumber = !isSales ? null : await (from i in mRepository.GetQueryable<SalesDocumentInfo>(i => i.DocumentId == id).AsNoTracking()
													  join q in Documents().AsNoTracking() on i.QuoteId equals (int?)q.Id
													  select q.Number).FirstOrDefaultAsync(cancellationToken);
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var payments = await (from p in mRepository.GetQueryable<BillingPayment>(p => p.InvoiceId == id).AsNoTracking()
								  join m in mRepository.GetQueryable<BillingPaymentMethod>().AsNoTracking() on p.MethodId equals m.Id
								  join u in users on p.CreatedByUserId equals u.Id
								  join i0 in infos on u.Id equals i0.UserId into uis
								  from i in uis.DefaultIfEmpty()
								  join x0 in mRepository.GetQueryable<BillingPaymentDetail>().AsNoTracking() on p.Id equals x0.PaymentId into xs
								  from x in xs.DefaultIfEmpty()
								  orderby p.PaymentDate descending, p.Id descending
								  select new { P = p, MethodName = m.Name, u.DisplayName, u.FirstName, u.LastName, u.UserName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName, Detail = x }).ToListAsync(cancellationToken);
			var events = await (from e in mRepository.GetQueryable<BillingDocumentEvent>(e => e.DocumentId == id).AsNoTracking()
								join t in mRepository.GetQueryable<BillingDocumentEventType>().AsNoTracking() on e.EventTypeId equals t.Id
								join u in users on e.UserId equals u.Id
								join i0 in infos on u.Id equals i0.UserId into uis
								from i in uis.DefaultIfEmpty()
								join p0 in mRepository.GetQueryable<BillingPayment>().AsNoTracking() on e.PaymentId equals (int?)p0.Id into ps
								from p in ps.DefaultIfEmpty()
								orderby e.Id
								select new { E = e, TypeName = t.Name, u.DisplayName, u.FirstName, u.LastName, u.UserName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName, PaymentNumber = p == null ? null : p.Number }).ToListAsync(cancellationToken);

			var isSnapshot = d0.IssuedAt != null;
			var (contactName, contactEmail, address) = isSnapshot ? (d0.BuyerContactName, d0.BuyerContactEmail, d0.BuyerAddress) : await BuyerCopyAsync(d0.BuyerCompanyId, d0.BuyerContactUserId, cancellationToken);
			var remitTo = await RemitToReader.ReadAsync(mRepository, companyId, cancellationToken);
			var taxRow = await mRepository.GetQueryable<BillingInvoiceTax>(t => t.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			return new InvoiceDto
			{
				SalesTax = taxRow == null ? null : InvoiceTaxes.ToDto(taxRow, d0.StatusId == BillingDocumentStatus.Draft),
				CanUseSalesTaxSettings = taxRow == null && await CanUseTaxSettingsAsync(d0, cancellationToken),
				RemitTo = remitTo,
				Id = d0.Id, Number = d0.Number, StatusId = d0.StatusId, ShownStatus = DocumentRules.ShownStatus(d0.StatusId, d0.Total, d0.PaidAmount, d0.WrittenOffAmount, d0.DueDate, today),
				BuyerCompanyId = d0.BuyerCompanyId, BuyerName = d0.BuyerName ?? h.LiveName, SourceKind = SourceKindOf(d0.SourceOrderId, d0.BilledMonth, jobRow?.Id, isSales), QuoteNumber = quoteNumber, SourceOrderId = d0.SourceOrderId, SourceOrderNumber = h.OrderNumber, JobId = jobRow?.Id, JobNumber = jobRow?.Number,
				PaymentMethodIds = await PlatformPayments.LimitAsync(mRepository, d0.SellerCompanyId, d0.ContextId, cancellationToken),
				PurchaseOrderNumber = d0.PurchaseOrderNumber, PreferredPaymentMethod = await QuotePayments.PreferredOfOrderAsync(mRepository, d0.SourceOrderId, cancellationToken),
				BilledMonth = d0.BilledMonth, IssueDate = IssueDateOf(d0.StatusId, d0.IssueDate, d0.DueDate), DueDate = d0.DueDate, Total = d0.Total,
				Balance = DocumentRules.BalanceOf(d0.StatusId, d0.Total, d0.PaidAmount, d0.WrittenOffAmount), DaysPastDue = DaysPastDue(d0.StatusId, d0.Total, d0.PaidAmount, d0.WrittenOffAmount, d0.DueDate, today), IsArchived = d0.IsArchived,
				SellerName = h.SellerName, BuyerContactUserId = d0.BuyerContactUserId, BuyerContactName = contactName, BuyerContactEmail = contactEmail,
				BuyerAddress = address, IsSnapshot = isSnapshot, PaymentTermId = d0.PaymentTermId!.Value, PaymentTermName = h.TermName, TaxRate = d0.TaxRate, Subtotal = d0.Subtotal,
				DiscountPercent = d0.DiscountPercent!.Value, DiscountAmount = d0.DiscountAmount!.Value, ShippingMethodName = h.MethodName, ShippingCost = d0.ShippingCost!.Value, ShipToAddress = d0.ShipToAddress, TaxAmount = d0.TaxAmount,
				CustomerNotes = d0.CustomerNote, InternalNotes = d0.InternalNote, IssuedAt = d0.IssuedAt,
				IssuedByName = h.HasIssuer ? Name(h.IssuerInfoFirst, h.IssuerInfoLast, h.IssuerDisplay, h.IssuerFirst, h.IssuerLast, h.IssuerUserName) : null,
				PaidAmount = d0.PaidAmount, WrittenOffAmount = d0.WrittenOffAmount, ClosedAt = d0.ClosedAt,
				ClosedByName = h.HasCloser ? Name(h.CloserInfoFirst, h.CloserInfoLast, h.CloserDisplay, h.CloserFirst, h.CloserLast, h.CloserUserName) : null, Reason = d0.CancelReason,
				Lines = lines.Select(l => new InvoiceLineDto { Id = l.Id, ProductId = l.ProductId, Sku = l.Sku, Name = l.Name, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.LineAmount }).ToList(),
				Payments = payments.Select(p => new InvoicePaymentDto
				{
					Id = p.P.Id, Number = p.P.Number, Amount = p.P.Amount, PaymentDate = p.P.PaymentDate, MethodId = p.P.MethodId, MethodName = p.MethodName, Reference = p.P.Reference, Note = p.P.Note, Details = p.Detail == null ? null : PaymentDetails.Of(p.Detail),
					IsVoid = p.P.IsVoid, VoidedAt = p.P.VoidedAt, VoidReason = p.P.VoidReason, CreatedByName = Name(p.InfoFirst, p.InfoLast, p.DisplayName, p.FirstName, p.LastName, p.UserName),
				}).ToList(),
				Events = events.Select(e => new InvoiceEventDto
				{
					Id = e.E.Id, TypeId = e.E.EventTypeId, TypeName = e.TypeName, At = e.E.CreationDate, UserName = Name(e.InfoFirst, e.InfoLast, e.DisplayName, e.FirstName, e.LastName, e.UserName),
					Amount = e.E.Amount, PaymentNumber = e.PaymentNumber, Note = e.E.Note,
				}).ToList(),
				Version = DocumentRules.VersionOf(d0.LatestUpdate),
			};
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly IDocumentNumberService mNumbers;
		private readonly TimeProvider mTime;
	}
}
