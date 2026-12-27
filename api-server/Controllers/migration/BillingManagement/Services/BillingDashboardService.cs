using api_server.CompanySettings;
using db_model.BillingManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IBillingDashboardService
	{
		/// <summary>The seller's dashboard figures for a range of 3, 6 or 12 months. Zeros and empty lists for a company that sells nothing and for the public company.</summary>
		Task<BillingDashboardDto> GetDashboardAsync(int companyId, int range, CancellationToken cancellationToken);

		/// <summary>One page of the seller's recurring charges.</summary>
		Task<RecurringChargePageDto> ListChargesAsync(int companyId, RecurringChargeListQuery query, CancellationToken cancellationToken);

		/// <summary>Every matching charge as a CSV file (bytes with a byte-order mark) and its file name.</summary>
		Task<(byte[] Content, string FileName)> ExportChargesAsync(int companyId, RecurringChargeListQuery query, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The seller's Billing Dashboard and its recurring charges table. Every query filters <c>SellerCompanyId</c> and is a grouped read, so the number of reads does not grow with the data. The money rules are
	/// the ones of items 14 and 15: MRR is the sum of <c>MonthlyAmount</c> (yearly divided by 12 per charge, already in the column), past due is <see cref="BillingBalanceReader.PastDue"/>, and the trend comes from the
	/// charge-month claims of invoices that are not void (a true history; stop and resume overwrite the charges).
	/// </summary>
	public sealed class BillingDashboardService : IBillingDashboardService
	{
		public BillingDashboardService(IRepository repository, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		private IQueryable<BillingDocument> Documents() => mRepository.GetQueryable<BillingDocument>().AsNoTracking();

		public async Task<BillingDashboardDto> GetDashboardAsync(int companyId, int range, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId)
			{
				var t0 = DateOnly.FromDateTime(mTime.GetUtcNow().UtcDateTime);
				return Build(range, t0, 0m, null, 0, 0m, 0, 0m, 0, MonthPoints(range, t0, new Dictionary<DateOnly, decimal>()), [], [], new BillingQualityDto { CollectionRate = null, InvoicesDue = 0, AverageDaysToPay = null, PaidInvoices = 0, InvoicesIssuedMtd = 0 });
			}
			// Query 1: the zone.
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, mTime.GetUtcNow(), out _);
			var thisMonth = DocumentRules.FirstOfMonth(today);
			var firstMonth = thisMonth.AddMonths(-(range - 1));
			var charges = mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == companyId).AsNoTracking();
			var active = charges.Where(c => c.StoppedFrom == null);

			// Query 2: MRR and the number of active charges.
			var mrr = await active.GroupBy(c => 1).Select(g => new { Mrr = g.Sum(c => c.MonthlyAmount), N = g.Count() }).FirstOrDefaultAsync(cancellationToken);

			// Query 3: the trend, from the claims of non-void invoices of this seller.
			var trendRows = await (from m in mRepository.GetQueryable<BillingRecurringChargeMonth>(m => m.Month >= firstMonth && m.Month <= thisMonth).AsNoTracking()
								   join c in charges on m.ChargeId equals c.Id
								   join i in Documents().Where(i => i.SellerCompanyId == companyId && i.StatusId != BillingDocumentStatus.Void) on m.InvoiceId equals i.Id
								   group c by m.Month into g
								   select new { Month = g.Key, Amount = g.Sum(c => c.MonthlyAmount) }).ToListAsync(cancellationToken);
			var trend = MonthPoints(range, today, trendRows.ToDictionary(r => r.Month, r => r.Amount));

			// Query 4: this month's MRR by product (grouped by product id and copied name), then the products' current names.
			var byProduct = await active.GroupBy(c => new { c.ProductId, c.Name }).Select(g => new { g.Key.ProductId, g.Key.Name, Amount = g.Sum(c => c.MonthlyAmount) }).ToListAsync(cancellationToken);
			var productIds = byProduct.Where(p => p.ProductId != null).Select(p => p.ProductId!.Value).Distinct().ToList();
			var names = productIds.Count == 0 ? [] : await mRepository.GetQueryable<Product>(p => productIds.Contains(p.Id)).AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
			var slices = byProduct.GroupBy(p => p.ProductId != null ? (object)p.ProductId.Value : "n:" + p.Name)
				.Select(g => new RevenueSliceDto { ProductId = g.First().ProductId, Name = g.First().ProductId is { } pid && names.TryGetValue(pid, out var n) ? n : g.First().Name, Amount = g.Sum(p => p.Amount), IsOther = false })
				.OrderByDescending(s => s.Amount).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
			if (slices.Count > 5)
			{
				var rest = slices.Skip(5).Sum(s => s.Amount);
				slices = slices.Take(5).Append(new RevenueSliceDto { ProductId = null, Name = "Other", Amount = rest, IsOther = true }).ToList();
			}

			// Query 5: the five largest accounts by active MRR (names from the join, so ties break by name).
			var top = await (from c in active
							 join b in mRepository.GetQueryable<Company>().AsNoTracking() on c.BuyerCompanyId equals b.Id
							 group c by new { c.BuyerCompanyId, b.Name } into g
							 select new { g.Key.BuyerCompanyId, g.Key.Name, Mrr = g.Sum(c => c.MonthlyAmount) })
							.OrderByDescending(a => a.Mrr).ThenBy(a => a.Name).Take(5).ToListAsync(cancellationToken);

			// Query 6: completed orders closed since a day before the range starts; the exact day test is in memory, in the seller's zone.
			var rangeStart = firstMonth;
			var fromUtc = DateTime.SpecifyKind(rangeStart.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddDays(-1);
			var closed = (await Documents().Where(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order && d.StatusId == BillingDocumentStatus.Completed && d.ClosedAt != null && d.ClosedAt >= fromUtc)
				.Select(d => new { d.Total, d.ClosedAt }).ToListAsync(cancellationToken))
				.Where(d => { var day = CompanyToday.DateOf(zone, d.ClosedAt!.Value); return day >= rangeStart && day <= today; }).ToList();

			// Query 7: past due by buyer, from the one balance reader.
			var pastDue = await BillingBalanceReader.PastDue(Documents(), companyId, today).GroupBy(d => d.BuyerCompanyId).Select(g => g.Sum(d => d.Total - d.PaidAmount - d.WrittenOffAmount)).ToListAsync(cancellationToken);

			var quality = await QualityAsync(companyId, today, cancellationToken);

			var previous = trend.Count >= 2 ? trend[^2].Amount : 0m;
			var mrrNow = mrr?.Mrr ?? 0m;
			return Build(range, today, mrrNow, previous == 0m ? null : decimal.Round((mrrNow - previous) / previous * 100m, 1, MidpointRounding.AwayFromZero), mrr?.N ?? 0, closed.Sum(d => d.Total), closed.Count,
				pastDue.Sum(), pastDue.Count, trend, slices,
				top.Select(a => new TopAccountDto { BuyerCompanyId = a.BuyerCompanyId, Name = a.Name, Mrr = a.Mrr }).ToList(), quality);
		}

		private static BillingDashboardDto Build(int range, DateOnly today, decimal mrr, decimal? change, int activeCharges, decimal completedRevenue, int completedCount, decimal pastDueAmount, int pastDueAccounts,
			List<MrrPointDto> trend, List<RevenueSliceDto> slices, List<TopAccountDto> top, BillingQualityDto quality) => new()
		{
			Range = range, Today = today, Mrr = mrr, MrrChangePct = change, AnnualRunRate = mrr * 12m, ActiveCharges = activeCharges, CompletedOrderRevenue = completedRevenue, CompletedOrderCount = completedCount,
			PastDueAmount = pastDueAmount, PastDueAccounts = pastDueAccounts, Trend = trend, RevenueByProduct = slices, TopAccounts = top, Quality = quality,
		};

		/// <summary>Exactly <paramref name="range"/> points, oldest first, the last one the current month; a month with no claim is 0.</summary>
		private static List<MrrPointDto> MonthPoints(int range, DateOnly today, IReadOnlyDictionary<DateOnly, decimal> amounts)
		{
			var thisMonth = DocumentRules.FirstOfMonth(today);
			var points = new List<MrrPointDto>();
			for (var i = range - 1; i >= 0; i--)
			{
				var m = thisMonth.AddMonths(-i);
				points.Add(new MrrPointDto { Month = m, Amount = amounts.TryGetValue(m, out var a) ? a : 0m });
			}
			return points;
		}

		/// <summary>Collection rate, average days to pay and invoices issued this month (Q-1): three reads.</summary>
		private async Task<BillingQualityDto> QualityAsync(int companyId, DateOnly today, CancellationToken cancellationToken)
		{
			var from = today.AddDays(-90);
			var monthStart = DocumentRules.FirstOfMonth(today);
			var seller = Documents().Where(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Invoice);
			// Collection: issued and closed invoices due in the last 90 days; paid over total, by amount.
			var due = await seller.Where(d => (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Closed) && d.DueDate >= from && d.DueDate <= today)
				.GroupBy(d => 1).Select(g => new { Paid = g.Sum(d => d.PaidAmount), Total = g.Sum(d => d.Total), N = g.Count() }).FirstOrDefaultAsync(cancellationToken);
			// Account credit is not money received: it counts neither as paid nor as due here.
			var dueIds = seller.Where(d => (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Closed) && d.DueDate >= from && d.DueDate <= today).Select(d => d.Id);
			var dueCredit = await mRepository.GetQueryable<BillingPayment>(p => p.SellerCompanyId == companyId && !p.IsVoid && p.MethodId == BillingPaymentMethod.AccountCredit && dueIds.Contains(p.InvoiceId)).AsNoTracking()
				.SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
			// Issued this month.
			var issuedMtd = await seller.CountAsync(d => (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Closed) && d.IssueDate >= monthStart && d.IssueDate <= today, cancellationToken);
			// Average days to pay: the invoices with a valid payment in the window, then those that are fully paid with the last payment date.
			var paidIds = await mRepository.GetQueryable<BillingPayment>(p => p.SellerCompanyId == companyId && !p.IsVoid && p.MethodId != BillingPaymentMethod.AccountCredit && p.PaymentDate >= from && p.PaymentDate <= today).AsNoTracking().Select(p => p.InvoiceId).Distinct().ToListAsync(cancellationToken);
			var paid = paidIds.Count == 0 ? [] : await (from p in mRepository.GetQueryable<BillingPayment>(p => paidIds.Contains(p.InvoiceId) && !p.IsVoid && p.MethodId != BillingPaymentMethod.AccountCredit).AsNoTracking()
														join d in seller.Where(d => d.StatusId == BillingDocumentStatus.Issued && d.PaidAmount + d.WrittenOffAmount >= d.Total) on p.InvoiceId equals d.Id
														group p by new { d.Id, d.IssueDate } into g
														select new { g.Key.IssueDate, Last = g.Max(p => p.PaymentDate) }).ToListAsync(cancellationToken);
			var inWindow = paid.Where(p => p.Last >= from && p.Last <= today).ToList();
			return new BillingQualityDto
			{
				CollectionRate = due == null || due.N == 0 || due.Total - dueCredit == 0m ? null : decimal.Round((due.Paid - dueCredit) / (due.Total - dueCredit) * 100m, 1, MidpointRounding.AwayFromZero), InvoicesDue = due?.N ?? 0,
				AverageDaysToPay = inWindow.Count == 0 ? null : decimal.Round((decimal)inWindow.Average(p => p.Last.DayNumber - p.IssueDate.DayNumber), 1, MidpointRounding.AwayFromZero), PaidInvoices = inWindow.Count,
				InvoicesIssuedMtd = issuedMtd,
			};
		}

		// ---------------------------------------------------------------- recurring charges

		private sealed class ChargeRow
		{
			public int Id { get; set; }
			public int BuyerCompanyId { get; set; }
			public string BuyerName { get; set; } = default!;
			public int OrderId { get; set; }
			public string OrderNumber { get; set; } = default!;
			public string Sku { get; set; } = default!;
			public string Name { get; set; } = default!;
			public decimal Quantity { get; set; }
			public string Unit { get; set; } = default!;
			public decimal MonthlyAmount { get; set; }
			public decimal LineAmount { get; set; }
			public DateOnly StartMonth { get; set; }
			public DateOnly? StoppedFrom { get; set; }
		}

		private IQueryable<ChargeRow> ChargeRows(int companyId, RecurringChargeListQuery query)
		{
			var rows = from c in mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == companyId).AsNoTracking()
					   join b in mRepository.GetQueryable<Company>().AsNoTracking() on c.BuyerCompanyId equals b.Id
					   join o in Documents() on c.OrderId equals o.Id
					   join l in mRepository.GetQueryable<BillingDocumentLine>().AsNoTracking() on c.OrderLineId equals l.Id
					   select new ChargeRow
					   {
						   Id = c.Id, BuyerCompanyId = c.BuyerCompanyId, BuyerName = b.Name, OrderId = c.OrderId, OrderNumber = o.Number, Sku = c.Sku, Name = c.Name, Quantity = c.Quantity, Unit = c.Unit,
						   MonthlyAmount = c.MonthlyAmount, LineAmount = l.LineAmount, StartMonth = c.StartMonth, StoppedFrom = c.StoppedFrom,
					   };
			if (query.Status == "active") rows = rows.Where(r => r.StoppedFrom == null);
			else if (query.Status == "stopped") rows = rows.Where(r => r.StoppedFrom != null);
			var term = PurchaseRules.Normalize(query.Search)?.ToLowerInvariant();
			if (term != null) rows = rows.Where(r => r.BuyerName.ToLower().Contains(term) || r.Name.ToLower().Contains(term) || r.Sku.ToLower().Contains(term) || r.OrderNumber.ToLower().Contains(term));
			var desc = query.Descending;
			IOrderedQueryable<ChargeRow> ordered = (query.Sort ?? "account") switch
			{
				"service" => desc ? rows.OrderByDescending(r => r.Name) : rows.OrderBy(r => r.Name),
				"amount" => desc ? rows.OrderByDescending(r => r.MonthlyAmount) : rows.OrderBy(r => r.MonthlyAmount),
				"since" => desc ? rows.OrderByDescending(r => r.StartMonth) : rows.OrderBy(r => r.StartMonth),
				_ => desc ? rows.OrderByDescending(r => r.BuyerName) : rows.OrderBy(r => r.BuyerName),
			};
			return desc ? ordered.ThenByDescending(r => r.Id) : ordered.ThenBy(r => r.Id);
		}

		/// <summary>The rows as DTOs, with the next bill month from one read of the claims of the given charges.</summary>
		private async Task<List<RecurringChargeRowDto>> ToDtosAsync(List<ChargeRow> rows, CancellationToken cancellationToken)
		{
			var ids = rows.Select(r => r.Id).ToList();
			var claims = ids.Count == 0 ? [] : (await mRepository.GetQueryable<BillingRecurringChargeMonth>(m => ids.Contains(m.ChargeId)).AsNoTracking().Select(m => new { m.ChargeId, m.Month }).ToListAsync(cancellationToken))
				.GroupBy(m => m.ChargeId).ToDictionary(g => g.Key, g => g.Select(m => m.Month).ToHashSet());
			var pauses = ids.Count == 0 ? [] : (await mRepository.GetQueryable<BillingRecurringPause>(p => ids.Contains(p.ChargeId)).AsNoTracking().ToListAsync(cancellationToken))
				.GroupBy(p => p.ChargeId).ToDictionary(g => g.Key, g => g.ToList());
			return rows.Select(r =>
			{
				var period = PurchaseRules.PeriodOf(r.Unit);
				return new RecurringChargeRowDto
				{
					Id = r.Id, BuyerCompanyId = r.BuyerCompanyId, BuyerName = r.BuyerName, OrderId = r.OrderId, OrderNumber = r.OrderNumber, Sku = r.Sku, Name = r.Name, Quantity = r.Quantity, Unit = r.Unit,
					Period = period, Amount = period == PurchaseRules.PeriodYear ? r.LineAmount : r.MonthlyAmount, MonthlyAmount = r.MonthlyAmount, StartMonth = r.StartMonth,
					NextBill = PurchaseRules.NextBill(r.StartMonth, r.StoppedFrom, claims.GetValueOrDefault(r.Id) ?? [], pauses.GetValueOrDefault(r.Id)), IsActive = r.StoppedFrom == null, StoppedFrom = r.StoppedFrom,
				};
			}).ToList();
		}

		public async Task<RecurringChargePageDto> ListChargesAsync(int companyId, RecurringChargeListQuery query, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return new RecurringChargePageDto { Items = [], TotalMatching = 0, Page = query.Page, PageSize = query.PageSize };
			var rows = ChargeRows(companyId, query);
			var total = await rows.CountAsync(cancellationToken);
			var page = total == 0 ? [] : await rows.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			return new RecurringChargePageDto { Items = await ToDtosAsync(page, cancellationToken), TotalMatching = total, Page = query.Page, PageSize = query.PageSize };
		}

		public async Task<(byte[] Content, string FileName)> ExportChargesAsync(int companyId, RecurringChargeListQuery query, CancellationToken cancellationToken)
		{
			var zone = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, mTime.GetUtcNow(), out _);
			var dtos = companyId == CompanyConsts.PublicCompanyId ? [] : await ToDtosAsync(await ChargeRows(companyId, query).ToListAsync(cancellationToken), cancellationToken);
			return (PurchaseRules.CsvFile(dtos), $"recurring-charges-{today:yyyy-MM-dd}.csv");
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
