using api_server.CompanySettings;
using db_model.BillingManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IPurchaseInvoicesService
	{
		/// <summary>One page of the caller's visible invoices with the KPI figures.</summary>
		Task<PurchaseInvoiceListDto> ListAsync(int companyId, PurchaseInvoiceListQuery query, CancellationToken cancellationToken);

		/// <summary>BalanceDue, PastDueCount and PastDueAmount of <see cref="ListAsync"/> without filters, summed in the database.</summary>
		Task<(decimal BalanceDue, int PastDueCount, decimal PastDueAmount)> OutstandingAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The invoices of one order of the caller: its own, and those that billed a monthly charge of it. Newest first, issued ones only.</summary>
		Task<List<PurchaseInvoiceListItemDto>> ForOrderAsync(int companyId, int orderId, CancellationToken cancellationToken);

		/// <summary>InvoiceNotFound on failure (also another buyer's invoice, a draft and a never-issued void invoice).</summary>
		Task<PurchaseResult<PurchaseInvoiceDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The buyer's view of invoices. The rows are one narrow read of the buyer's visible invoices (the buyer index; a buyer has tens to a few hundred); the shown status, the KPIs, sort and paging run in memory,
	/// because past due needs each seller's own calendar day. The limit: a buyer with thousands of invoices would need a SQL form. Void payments, notes, the activity log and the archive flag are never read.
	/// </summary>
	public sealed class PurchaseInvoicesService : IPurchaseInvoicesService
	{
		public PurchaseInvoicesService(IRepository repository, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		private IQueryable<BillingDocument> Documents() => mRepository.GetQueryable<BillingDocument>().AsNoTracking();

		private async Task<Dictionary<int, DateOnly>> TodaysAsync(IEnumerable<int> sellerIds, CancellationToken cancellationToken)
		{
			var result = new Dictionary<int, DateOnly>();
			var now = mTime.GetUtcNow();
			foreach (var id in sellerIds.Distinct()) result[id] = CompanyToday.In(await mSettings.GetTimeZoneIdAsync(id, cancellationToken), now, out _);
			return result;
		}

		private sealed class Row
		{
			public int Id { get; set; }
			public string Number { get; set; } = default!;
			public short StatusId { get; set; }
			public int SellerCompanyId { get; set; }
			public string SellerName { get; set; } = default!;
			public int? SourceOrderId { get; set; }
			public string? SourceOrderNumber { get; set; }
			public DateOnly? BilledMonth { get; set; }
			public DateOnly IssueDate { get; set; }
			public DateOnly? DueDate { get; set; }
			public decimal Total { get; set; }
			public decimal PaidAmount { get; set; }
			public decimal WrittenOffAmount { get; set; }
		}

		private static string Shown(Row r, DateOnly today) => DocumentRules.ShownStatus(r.StatusId, r.Total, r.PaidAmount, r.WrittenOffAmount, r.DueDate, today);
		private static decimal Balance(Row r) => DocumentRules.BalanceOf(r.StatusId, r.Total, r.PaidAmount, r.WrittenOffAmount);
		private static int? DaysPastDue(Row r, DateOnly today) =>
			r.StatusId == BillingDocumentStatus.Issued && r.Total - r.PaidAmount - r.WrittenOffAmount > 0 && r.DueDate is { } due && due < today ? today.DayNumber - due.DayNumber : null;

		private static PurchaseInvoiceListItemDto ToItem(Row r, DateOnly today) => new()
		{
			Id = r.Id, Number = r.Number, SellerCompanyId = r.SellerCompanyId, SellerName = r.SellerName, ShownStatus = Shown(r, today), SourceKind = PurchaseRules.SourceKindOf(r.SourceOrderId, r.BilledMonth),
			SourceOrderId = r.SourceOrderId, SourceOrderNumber = r.SourceOrderNumber, BilledMonth = r.BilledMonth, IssueDate = r.IssueDate, DueDate = r.DueDate ?? r.IssueDate, Total = r.Total,
			Balance = Balance(r), DaysPastDue = DaysPastDue(r, today),
		};

		private IQueryable<Row> Rows(IQueryable<BillingDocument> invoices) =>
			from d in invoices
			join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
			join o0 in Documents().Where(o => o.DocumentTypeId == BillingDocumentType.Order) on d.SourceOrderId equals (int?)o0.Id into os
			from o in os.DefaultIfEmpty()
			select new Row
			{
				Id = d.Id, Number = d.Number, StatusId = d.StatusId, SellerCompanyId = d.SellerCompanyId, SellerName = s.Name, SourceOrderId = d.SourceOrderId, SourceOrderNumber = o == null ? null : o.Number,
				BilledMonth = d.BilledMonth, IssueDate = d.IssueDate, DueDate = d.DueDate, Total = d.Total, PaidAmount = d.PaidAmount, WrittenOffAmount = d.WrittenOffAmount,
			};

		public async Task<List<PurchaseInvoiceListItemDto>> ForOrderAsync(int companyId, int orderId, CancellationToken cancellationToken)
		{
			var charges = mRepository.GetQueryable<BillingRecurringCharge>(c => c.OrderId == orderId && c.BuyerCompanyId == companyId).AsNoTracking().Select(c => c.Id);
			var monthly = mRepository.GetQueryable<BillingRecurringChargeMonth>(m => charges.Contains(m.ChargeId)).Select(m => m.InvoiceId);
			var firstDays = mRepository.GetQueryable<BillingRecurringFirstDays>(f => charges.Contains(f.ChargeId)).Select(f => f.InvoiceId);
			var invoices = Documents().Where(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.InvoiceVisible)
				.Where(d => d.SourceOrderId == orderId || monthly.Contains(d.Id) || firstDays.Contains(d.Id));
			var rows = await Rows(invoices).ToListAsync(cancellationToken);
			var todays = await TodaysAsync(rows.Select(r => r.SellerCompanyId), cancellationToken);
			return rows.OrderByDescending(r => r.IssueDate).ThenByDescending(r => r.Id).Select(r => ToItem(r, todays[r.SellerCompanyId])).ToList();
		}

		public async Task<PurchaseInvoiceListDto> ListAsync(int companyId, PurchaseInvoiceListQuery query, CancellationToken cancellationToken)
		{
			var page = query.Page;
			var pageSize = query.PageSize;
			var invoices = Documents().Where(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.InvoiceVisible);
			if (query.SellerCompanyId != null) invoices = invoices.Where(d => d.SellerCompanyId == query.SellerCompanyId);
			// Query 1: the visible invoices, narrow.
			var rows = await Rows(invoices).ToListAsync(cancellationToken);
			// Query 2: each seller's zone (once per seller).
			var todays = await TodaysAsync(rows.Select(r => r.SellerCompanyId), cancellationToken);

			// The KPIs: every visible row, after the seller filter only.
			var past = rows.Where(r => Shown(r, todays[r.SellerCompanyId]) == DocumentRules.ShownPastDue).ToList();
			var paidThisYear = 0m;
			// The invoices of the payments in that figure, for the filter "paid-year".
			HashSet<int> paidThisYearIds = [];
			if (rows.Count > 0)
			{
				// Query 3: the buyer's valid payments since January 1 of the earliest year in play.
				var from = new DateOnly(todays.Values.Min(t => t.Year), 1, 1);
				var payments = await mRepository.GetQueryable<BillingPayment>(p => p.BuyerCompanyId == companyId && !p.IsVoid && p.MethodId != BillingPaymentMethod.AccountCredit && p.MethodId != BillingPaymentMethod.Return && p.PaymentDate >= from && (query.SellerCompanyId == null || p.SellerCompanyId == query.SellerCompanyId)).AsNoTracking()
					.Select(p => new { p.SellerCompanyId, p.InvoiceId, p.Amount, p.PaymentDate }).ToListAsync(cancellationToken);
				var counted = payments.Where(p => todays.TryGetValue(p.SellerCompanyId, out var t) && p.PaymentDate.Year == t.Year).ToList();
				paidThisYear = counted.Sum(p => p.Amount);
				paidThisYearIds = counted.Select(p => p.InvoiceId).ToHashSet();
			}
			var summary = new PurchaseInvoiceSummaryDto { BalanceDue = rows.Sum(Balance), PastDueAmount = past.Sum(Balance), PastDueCount = past.Count, PaidThisYear = paidThisYear };

			var filtered = rows.AsEnumerable();
			var status = query.Status ?? PurchaseRules.FilterAll;
			filtered = status switch
			{
				PurchaseRules.FilterAll => filtered,
				PurchaseRules.FilterUnpaid => filtered.Where(r => Balance(r) > 0),
				PurchaseRules.FilterPaidYear => filtered.Where(r => paidThisYearIds.Contains(r.Id)),
				_ => filtered.Where(r => Shown(r, todays[r.SellerCompanyId]) == status),
			};
			if (query.Source != null) filtered = filtered.Where(r => PurchaseRules.SourceKindOf(r.SourceOrderId, r.BilledMonth) == query.Source);
			var term = PurchaseRules.Normalize(query.Search)?.ToLowerInvariant();
			if (term != null) filtered = filtered.Where(r => r.Number.ToLowerInvariant().Contains(term) || r.SellerName.ToLowerInvariant().Contains(term) || (r.SourceOrderNumber != null && r.SourceOrderNumber.ToLowerInvariant().Contains(term)));
			var list = filtered.ToList();
			var desc = query.Descending;
			IOrderedEnumerable<Row> ordered = (query.Sort ?? "date") switch
			{
				"due" => desc ? list.OrderByDescending(r => r.DueDate) : list.OrderBy(r => r.DueDate),
				"amount" => desc ? list.OrderByDescending(r => r.Total) : list.OrderBy(r => r.Total),
				"seller" => desc ? list.OrderByDescending(r => r.SellerName, StringComparer.OrdinalIgnoreCase) : list.OrderBy(r => r.SellerName, StringComparer.OrdinalIgnoreCase),
				_ => desc ? list.OrderByDescending(r => r.IssueDate) : list.OrderBy(r => r.IssueDate),
			};
			ordered = desc ? ordered.ThenByDescending(r => r.Id) : ordered.ThenBy(r => r.Id);
			var found = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
			return new PurchaseInvoiceListDto { Items = found.Select(r => ToItem(r, todays[r.SellerCompanyId])).ToList(), TotalMatching = list.Count, Page = page, PageSize = pageSize, Summary = summary };
		}

		public async Task<(decimal BalanceDue, int PastDueCount, decimal PastDueAmount)> OutstandingAsync(int companyId, CancellationToken cancellationToken)
		{
			// Only an issued invoice has a balance (DocumentRules.BalanceOf); it is past due with a balance above zero and a due date before the seller's today (ShownStatus).
			var groups = await Documents().Where(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.InvoiceVisible).Where(d => d.StatusId == BillingDocumentStatus.Issued)
				.GroupBy(d => new { d.SellerCompanyId, d.DueDate })
				.Select(g => new
				{
					g.Key.SellerCompanyId,
					g.Key.DueDate,
					Balance = g.Sum(d => d.Total - d.PaidAmount - d.WrittenOffAmount),
					Open = g.Count(d => d.Total - d.PaidAmount - d.WrittenOffAmount > 0),
					OpenBalance = g.Sum(d => d.Total - d.PaidAmount - d.WrittenOffAmount > 0 ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
				}).ToListAsync(cancellationToken);
			var todays = await TodaysAsync(groups.Select(g => g.SellerCompanyId), cancellationToken);
			var past = groups.Where(g => g.DueDate is { } due && due < todays[g.SellerCompanyId]).ToList();
			return (groups.Sum(g => g.Balance), past.Sum(g => g.Open), past.Sum(g => g.OpenBalance));
		}

		public async Task<PurchaseResult<PurchaseInvoiceDto>> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var h = await (from d in Documents().Where(d => d.Id == id && d.BuyerCompanyId == companyId).Where(PurchaseRules.InvoiceVisible)
						   join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
						   join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
						   join t in mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking() on d.PaymentTermId equals (short?)t.Id
						   join o0 in Documents().Where(o => o.DocumentTypeId == BillingDocumentType.Order) on d.SourceOrderId equals (int?)o0.Id into os
						   from o in os.DefaultIfEmpty()
						   select new { Doc = d, SellerName = s.Name, LiveName = c.Name, TermName = t.Name, OrderNumber = o == null ? null : o.Number }).SingleOrDefaultAsync(cancellationToken);
			if (h == null) return PurchaseResult<PurchaseInvoiceDto>.Fail(PurchaseOutcome.InvoiceNotFound);
			var d0 = h.Doc;
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var taxRow = await mRepository.GetQueryable<BillingInvoiceTax>(t => t.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var payments = await (from p in mRepository.GetQueryable<BillingPayment>(p => p.InvoiceId == id && !p.IsVoid).AsNoTracking()
								  join m in mRepository.GetQueryable<BillingPaymentMethod>().AsNoTracking() on p.MethodId equals m.Id
								  orderby p.PaymentDate descending, p.Id descending
								  select new PurchasePaymentDto { Number = p.Number, Amount = p.Amount, PaymentDate = p.PaymentDate, MethodName = m.Name, Reference = p.Reference }).ToListAsync(cancellationToken);
			var today = (await TodaysAsync([d0.SellerCompanyId], cancellationToken))[d0.SellerCompanyId];
			var row = new Row
			{
				Id = d0.Id, Number = d0.Number, StatusId = d0.StatusId, SellerCompanyId = d0.SellerCompanyId, SellerName = h.SellerName, SourceOrderId = d0.SourceOrderId, SourceOrderNumber = h.OrderNumber,
				BilledMonth = d0.BilledMonth, IssueDate = d0.IssueDate, DueDate = d0.DueDate, Total = d0.Total, PaidAmount = d0.PaidAmount, WrittenOffAmount = d0.WrittenOffAmount,
			};
			var item = ToItem(row, today);
			var parts = d0.BilledMonth is { } billed ? SalesBilling.Parts(lines, await ClaimsAsync(id, cancellationToken), billed) : null;
			// The seller's remit-to, not the caller's.
			var remitTo = await RemitToReader.ReadAsync(mRepository, d0.SellerCompanyId, cancellationToken);
			return PurchaseResult<PurchaseInvoiceDto>.Ok(new PurchaseInvoiceDto
			{
				RemitTo = remitTo,
				PurchaseOrderNumber = d0.PurchaseOrderNumber, PreferredPaymentMethod = await QuotePayments.PreferredOfOrderAsync(mRepository, d0.SourceOrderId, cancellationToken),
				Id = item.Id, Number = item.Number, SellerCompanyId = item.SellerCompanyId, SellerName = item.SellerName, ShownStatus = item.ShownStatus, SourceKind = item.SourceKind, SourceOrderId = item.SourceOrderId,
				SourceOrderNumber = item.SourceOrderNumber, BilledMonth = item.BilledMonth, IssueDate = item.IssueDate, DueDate = item.DueDate, Total = item.Total, Balance = item.Balance, DaysPastDue = item.DaysPastDue,
				BuyerName = d0.BuyerName ?? h.LiveName, BuyerAddress = d0.BuyerAddress, BuyerContactName = d0.BuyerContactName, BuyerContactEmail = d0.BuyerContactEmail, PaymentTermName = h.TermName,
				TaxRate = d0.TaxRate, Subtotal = d0.Subtotal, DiscountPercent = d0.DiscountPercent ?? 0m, DiscountAmount = d0.DiscountAmount ?? 0m, ShippingCost = d0.ShippingCost ?? 0m, ShipToAddress = d0.ShipToAddress,
				TaxLines = taxRow == null ? null : InvoiceTaxes.LinesOf(taxRow),
				TaxAmount = d0.TaxAmount, CustomerNotes = d0.CustomerNote, PaidAmount = d0.PaidAmount, WrittenOffAmount = d0.WrittenOffAmount,
				Lines = lines.Select((l, i) => new PurchaseInvoiceLineDto { Part = parts?[i], Id = l.Id, Sku = l.Sku, Name = l.Name, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.LineAmount, IsRecurring = false }).ToList(),
				Payments = payments,
			});
		}

		private async Task<List<SalesBilling.Claim>> ClaimsAsync(int invoiceId, CancellationToken cancellationToken)
		{
			var months = await (from m in mRepository.GetQueryable<BillingRecurringChargeMonth>(m => m.InvoiceId == invoiceId).AsNoTracking()
								join c in mRepository.GetQueryable<BillingRecurringCharge>().AsNoTracking() on m.ChargeId equals c.Id
								select new { m.ChargeId, m.Month, c.MonthlyAmount }).ToListAsync(cancellationToken);
			var firstDays = await mRepository.GetQueryable<BillingRecurringFirstDays>(f => f.InvoiceId == invoiceId).AsNoTracking()
				.Select(f => new { f.ChargeId, f.FromDate, f.Amount }).ToListAsync(cancellationToken);
			return months.Select(m => new SalesBilling.Claim(m.ChargeId, m.Month, m.MonthlyAmount, false))
				.Concat(firstDays.Select(f => new SalesBilling.Claim(f.ChargeId, f.FromDate, f.Amount, true))).ToList();
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
