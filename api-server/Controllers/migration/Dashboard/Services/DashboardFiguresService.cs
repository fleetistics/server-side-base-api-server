using api_server.Assets;
using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Inventory;
using api_server.Jobs;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Dashboard
{
	public sealed class DashboardJobQuery
	{
		public short? Step { get; set; }
		public short? Kind { get; set; }
		/// <summary>A customer key of the jobs figures: c&lt;company id&gt; or u&lt;user id&gt;.</summary>
		public string? Customer { get; set; }
		public bool Upcoming { get; set; }
		/// <summary>A group of Home's Jobs section (late, invoice, unscheduled, action) or open for all its jobs; the other filters are then not used.</summary>
		public string? Group { get; set; }
		public int Page { get; set; } = 1;
	}

	public interface IDashboardFiguresService
	{
		Task<DashboardAssetsDto> AssetsAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<DashboardJobsDto> JobsAsync(int companyId, CancellationToken cancellationToken);
		Task<DashboardJobPageDto> JobListAsync(int companyId, DashboardJobQuery query, CancellationToken cancellationToken);
		Task<DashboardJobProgressDto> JobProgressAsync(int companyId, CancellationToken cancellationToken);
		Task<DashboardStockDto> StockAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<DashboardAgingDto> AgingAsync(int companyId, CancellationToken cancellationToken);
		Task<DashboardInvoicedDto> InvoicedAsync(int companyId, CancellationToken cancellationToken);
		Task<DashboardRevenueDto> RevenueAsync(int companyId, CancellationToken cancellationToken);
	}

	/// <summary>The figures of the dashboards. Each uses the service or shared reader of the page it opens; counts and sums are made in the database.</summary>
	public sealed class DashboardFiguresService(IRepository repository, IAssetsService assets, IStockService stock, ICompanySettingsService settings, TimeProvider time) : IDashboardFiguresService
	{
		private const int TopRows = 5;
		private const int People = 10;
		private const int PageSize = 20;
		private const int Weeks = 8;
		private const int Months = 12;

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		public async Task<DashboardAssetsDto> AssetsAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			new() { Statuses = (await assets.StatusCountsAsync(companyId, userId, cancellationToken)).Select(s => new DashboardCountDto { Id = s.Key, Count = s.Value }).OrderBy(s => s.Id).ToList() };

		private IQueryable<Job> Jobs(int companyId) => repository.GetQueryable<Job>(j => j.CompanyId == companyId).AsNoTracking();

		/// <summary>Planned today or later, not cancelled and not completed or beyond.</summary>
		private static IQueryable<Job> Upcoming(IQueryable<Job> jobs, DateOnly today) =>
			jobs.Where(j => j.PlannedDate >= today && j.StepId != JobStep.Cancelled && !JobProgress.DoneSteps.Contains(j.StepId));

		private static DashboardJobDto ToJob(Job j) =>
			new() { Id = j.Id, Number = j.Number, Title = j.Title, Customer = j.CompanyName ?? j.ContactName, KindId = j.KindId, StepId = j.StepId, PlannedDate = j.PlannedDate };

		public async Task<DashboardJobsDto> JobsAsync(int companyId, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var steps = await Jobs(companyId).GroupBy(j => j.StepId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			var kinds = await Jobs(companyId).GroupBy(j => j.KindId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			// A customer is the contact's company, or the contact when there is none.
			var customers = await Jobs(companyId).Where(j => j.KindId == JobKind.Customer && j.StepId != JobStep.Cancelled)
				.GroupBy(j => new { j.ContactCompanyId, UserId = j.ContactCompanyId == null ? j.ContactUserId : 0 })
				.Select(g => new { g.Key.ContactCompanyId, g.Key.UserId, Name = g.Max(j => j.CompanyName ?? j.ContactName), Count = g.Count() })
				.OrderByDescending(c => c.Count).ThenBy(c => c.Name).Take(TopRows).ToListAsync(cancellationToken);
			var upcoming = Upcoming(Jobs(companyId), today);
			return new DashboardJobsDto
			{
				Steps = steps.OrderBy(s => s.Key).Select(s => new DashboardCountDto { Id = s.Key, Count = s.Count }).ToList(),
				Kinds = kinds.OrderBy(s => s.Key).Select(s => new DashboardCountDto { Id = s.Key, Count = s.Count }).ToList(),
				Customers = customers.Select(c => new DashboardNamedDto { Id = c.ContactCompanyId is { } company ? $"c{company}" : $"u{c.UserId}", Name = c.Name!, Value = c.Count }).ToList(),
				Upcoming = (await upcoming.OrderBy(j => j.PlannedDate).ThenBy(j => j.Number).Take(TopRows).ToListAsync(cancellationToken)).Select(ToJob).ToList(),
				UpcomingTotal = await upcoming.CountAsync(cancellationToken),
			};
		}

		public async Task<DashboardJobPageDto> JobListAsync(int companyId, DashboardJobQuery query, CancellationToken cancellationToken)
		{
			if (query.Group is { Length: > 0 } group)
			{
				var rows = JobAttention.Of(JobAttention.Rows(repository, companyId, await TodayAsync(companyId, cancellationToken)), group);
				return await PageAsync(JobAttention.Ordered(rows).Select(r => r.Job), rows.Select(r => r.Job), query.Page, cancellationToken);
			}
			var jobs = Jobs(companyId);
			if (query.Step is { } step) jobs = jobs.Where(j => j.StepId == step);
			if (query.Kind is { } kind) jobs = jobs.Where(j => j.KindId == kind);
			if (query.Customer is { Length: > 1 } key && int.TryParse(key.AsSpan(1), out var id))
			{
				// The rows of a customer figure: customer jobs that are not cancelled.
				jobs = jobs.Where(j => j.KindId == JobKind.Customer && j.StepId != JobStep.Cancelled);
				jobs = key[0] == 'c' ? jobs.Where(j => j.ContactCompanyId == id) : jobs.Where(j => j.ContactCompanyId == null && j.ContactUserId == id);
			}
			if (query.Upcoming) jobs = Upcoming(jobs, await TodayAsync(companyId, cancellationToken));
			var ordered = query.Upcoming ? jobs.OrderBy(j => j.PlannedDate).ThenBy(j => j.Number) : jobs.OrderByDescending(j => j.Number).ThenBy(j => j.Id);
			return await PageAsync(ordered, jobs, query.Page, cancellationToken);
		}

		private async Task<DashboardJobPageDto> PageAsync(IQueryable<Job> ordered, IQueryable<Job> all, int page, CancellationToken cancellationToken) => new()
		{
			Items = (await ordered.Skip((Math.Clamp(page, 1, 10_000) - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken)).Select(ToJob).ToList(),
			Total = await all.CountAsync(cancellationToken),
			PageSize = PageSize,
		};

		public async Task<DashboardJobProgressDto> JobProgressAsync(int companyId, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
			var first = monday.AddDays(-7 * (Weeks - 1));
			var days = await JobProgressReader.Planned(repository, companyId, first, monday.AddDays(6))
				.GroupBy(j => new { j.PlannedDate, j.StepId }).Select(g => new { g.Key.PlannedDate, g.Key.StepId, Count = g.Count() }).ToListAsync(cancellationToken);
			var from = today.AddDays(-29);
			var people = await JobProgressReader.Planned(repository, companyId, from, today).Where(j => JobProgress.DoneSteps.Contains(j.StepId))
				.GroupBy(j => j.AssigneeUserId).Select(g => new { g.Key, Count = g.Count() }).OrderByDescending(p => p.Count).ThenBy(p => p.Key).Take(People).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, people.Where(p => p.Key != null).Select(p => p.Key!.Value).ToList(), cancellationToken);
			return new DashboardJobProgressDto
			{
				Weeks = Enumerable.Range(0, Weeks).Select(i =>
				{
					var start = first.AddDays(7 * i);
					var week = days.Where(d => d.PlannedDate >= start && d.PlannedDate < start.AddDays(7)).ToList();
					return new DashboardWeekDto { Start = start, Planned = week.Sum(d => d.Count), Completed = week.Where(d => JobProgress.DoneSteps.Contains(d.StepId)).Sum(d => d.Count) };
				}).ToList(),
				People = people.Select(p => new DashboardNamedDto
				{
					Id = p.Key?.ToString() ?? "", Name = p.Key is { } user ? names.GetValueOrDefault(user) ?? $"User {user}" : "Unassigned", Value = p.Count,
				}).ToList(),
				From = from,
				Today = today,
			};
		}

		public async Task<DashboardStockDto> StockAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var (statuses, highest) = await stock.BreakdownAsync(companyId, userId, TopRows, cancellationToken);
			return new DashboardStockDto
			{
				Statuses = statuses.Select(s => new DashboardCountDto { Id = s.Key, Count = s.Value }).OrderBy(s => s.Id).ToList(),
				HighestValue = highest.Select(i => new DashboardNamedDto { Id = i.Id.ToString(), Name = i.Name, Value = i.Value ?? 0 }).ToList(),
			};
		}

		public async Task<DashboardAgingDto> AgingAsync(int companyId, CancellationToken cancellationToken)
		{
			var accounts = await ReceivableReader.AgingAsync(repository, companyId, await TodayAsync(companyId, cancellationToken), cancellationToken);
			var top = accounts.OrderByDescending(a => a.Total).ThenBy(a => a.BuyerCompanyId).Take(TopRows).ToList();
			var ids = top.Select(a => a.BuyerCompanyId).ToList();
			var names = await repository.GetQueryable<Company>(c => ids.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			return new DashboardAgingDto
			{
				Current = accounts.Sum(a => a.Total - a.PastDue),
				Days30 = accounts.Sum(a => a.First),
				Days60 = accounts.Sum(a => a.Second),
				Days90 = accounts.Sum(a => a.Third),
				Older = accounts.Sum(a => a.Older),
				Total = accounts.Sum(a => a.Total),
				Accounts = top.Select(a => new DashboardNamedDto { Id = a.BuyerCompanyId.ToString(), Name = names.GetValueOrDefault(a.BuyerCompanyId) ?? "Unknown account", Value = a.Total }).ToList(),
			};
		}

		public async Task<DashboardInvoicedDto> InvoicedAsync(int companyId, CancellationToken cancellationToken)
		{
			var thisMonth = DocumentRules.FirstOfMonth(await TodayAsync(companyId, cancellationToken));
			var first = thisMonth.AddMonths(-(Months - 1));
			var sums = await ReceivableReader.InvoicedByMonthAsync(repository, companyId, first, thisMonth.AddMonths(1), cancellationToken);
			return new DashboardInvoicedDto { Months = Enumerable.Range(0, Months).Select(i => first.AddMonths(i)).Select(m => new DashboardMonthDto { Month = m, Amount = sums.GetValueOrDefault(m) }).ToList() };
		}

		public async Task<DashboardRevenueDto> RevenueAsync(int companyId, CancellationToken cancellationToken)
		{
			var thisMonth = DocumentRules.FirstOfMonth(await TodayAsync(companyId, cancellationToken));
			var (mrr, active) = await RecurringRevenueReader.MrrAsync(repository, companyId, cancellationToken);
			var amounts = await RecurringRevenueReader.TrendAsync(repository, companyId, thisMonth.AddMonths(-(Months - 1)), thisMonth, cancellationToken);
			var products = await RecurringRevenueReader.ByProductAsync(repository, companyId, cancellationToken);
			var top = await RecurringRevenueReader.TopAccountsAsync(repository, companyId, TopRows, cancellationToken);
			var last = thisMonth.AddMonths(-1);
			var growth = await RecurringRevenueReader.GrowthAsync(repository, companyId, last.AddMonths(-1), last, TopRows, cancellationToken);
			var before = amounts.GetValueOrDefault(last);
			return new DashboardRevenueDto
			{
				Mrr = mrr,
				AnnualRunRate = mrr * 12m,
				ActiveCharges = active,
				MrrChangePercent = before == 0m ? null : decimal.Round((mrr - before) / before * 100m, 1, MidpointRounding.AwayFromZero),
				CompareMonth = last,
				Trend = Enumerable.Range(0, Months).Select(i => thisMonth.AddMonths(i - (Months - 1))).Select(m => new DashboardMonthDto { Month = m, Amount = amounts.GetValueOrDefault(m) }).ToList(),
				Products = products.Select(p => new DashboardNamedDto { Id = p.ProductId?.ToString() ?? "", Name = p.Name, Value = p.Amount }).ToList(),
				TopAccounts = top.Select(a => new DashboardNamedDto { Id = a.BuyerCompanyId.ToString(), Name = a.Name, Value = a.Mrr }).ToList(),
				Growth = growth.Select(g => new DashboardGrowthDto { BuyerCompanyId = g.BuyerCompanyId, Name = g.Name, Before = g.Before, Now = g.Now }).ToList(),
			};
		}
	}
}
