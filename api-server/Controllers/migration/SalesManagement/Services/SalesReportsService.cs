using api_server.CompanySettings;
using api_server.Jobs;
using api_server.Notifications;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.SalesManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SalesManagement
{
	public interface ISalesReportsService
	{
		/// <summary><paramref name="stageId"/>: Prospect or Lead.</summary>
		Task<SalesPipelineReportDto> PipelineAsync(int companyId, int userId, short stageId, SalesReportQuery query, CancellationToken cancellationToken);
		Task<SalesActivityReportDto> ActivityAsync(int companyId, int userId, SalesReportQuery query, CancellationToken cancellationToken);
		Task<SalesPerformanceReportDto> PerformanceAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<SalesFunnelReportDto> FunnelAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<List<SalesLeaderDto>> LeadersAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	/// <summary>The Sales reports, over what the user sees. Everything is grouped in the database. Nothing is kept about the past beyond what the rows themselves date.</summary>
	public sealed class SalesReportsService(IRepository repository, ICompanySettingsService settings, IOpportunitiesService opportunities, ISalesQuoteService quotes,
		ISalesOverviewService overview, TimeProvider time) : ISalesReportsService
	{
		public const int PageSize = 25;
		private const int Months = 6;
		private const int DefaultDays = 30;

		private sealed class Entry
		{
			public int Id { get; set; }
			public int CompanyId { get; set; }
			public string CompanyName { get; set; } = default!;
			public short? SourceId { get; set; }
			public string? Source { get; set; }
			public short TemperatureId { get; set; }
			public int? OwnerUserId { get; set; }
			public int? Fleet { get; set; }
			public decimal Value { get; set; }
			public DateTime Added { get; set; }
		}

		private IQueryable<Entry> Entries(int companyId, int userId, short stageId)
		{
			var links = SalesVisibility.Links(repository, companyId, userId);
			var closed = SalesAccess.IsClosed(companyId);
			return from e in repository.GetQueryable<PipelineEntry>(e => !closed && e.OwnerCompanyId == companyId && e.StageId == stageId && links.Any(l => l.ContactCompanyId == e.CompanyId)).AsNoTracking()
				   join c in repository.GetQueryable<Company>().AsNoTracking() on e.CompanyId equals c.Id
				   join i0 in repository.GetQueryable<CompanyInfo>().AsNoTracking() on c.Id equals i0.CompanyId into infos
				   from i in infos.DefaultIfEmpty()
				   join s0 in repository.GetQueryable<LeadSource>().AsNoTracking() on i.LeadSourceId equals (short?)s0.Id into sources
				   from s in sources.DefaultIfEmpty()
				   select new Entry
				   {
					   Id = e.Id, CompanyId = c.Id, CompanyName = c.Name, SourceId = s == null ? null : s.Id, Source = s == null ? null : s.Name, TemperatureId = e.TemperatureId,
					   OwnerUserId = i == null ? null : i.AccountManagerUserId, Fleet = i == null ? null : i.FleetVehicles, Value = e.EstimatedValue, Added = e.CreationDate,
				   };
		}

		public async Task<SalesPipelineReportDto> PipelineAsync(int companyId, int userId, short stageId, SalesReportQuery query, CancellationToken cancellationToken)
		{
			var rows = Entries(companyId, userId, stageId);
			var totals = await rows.GroupBy(r => 1).Select(g => new
			{
				Count = g.Count(), Hot = g.Count(r => r.TemperatureId == PipelineTemperature.Hot), Fleet = g.Average(r => (double?)r.Fleet), Value = g.Sum(r => r.Value),
			}).FirstOrDefaultAsync(cancellationToken);
			var sources = await rows.GroupBy(r => new { r.SourceId, r.Source }).Select(g => new { g.Key.SourceId, g.Key.Source, Count = g.Count(), Value = g.Sum(r => r.Value) }).ToListAsync(cancellationToken);
			var temperatures = await rows.GroupBy(r => r.TemperatureId).Select(g => new { Id = g.Key, Count = g.Count(), Value = g.Sum(r => r.Value) }).ToListAsync(cancellationToken);
			var owners = await rows.GroupBy(r => r.OwnerUserId).Select(g => new { Id = g.Key, Count = g.Count(), Value = g.Sum(r => r.Value) }).ToListAsync(cancellationToken);
			var temperatureNames = await repository.GetQueryable<PipelineTemperature>().AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);

			var open = SalesQueries.Opportunities(repository, companyId, userId).Where(o => o.StageId < OpportunityStage.ClosedWon);
			var openCount = await open.CountAsync(o => rows.Any(r => r.CompanyId == o.CompanyId), cancellationToken);

			var page = Math.Clamp(query.Page, 1, 1_000_000);
			var found = await rows.OrderByDescending(r => r.Value).ThenBy(r => r.CompanyName).ThenBy(r => r.Id).Skip((page - 1) * PageSize).Take(PageSize)
				.Select(r => new { Row = r, Open = open.Count(o => o.CompanyId == r.CompanyId) }).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, owners.Where(o => o.Id != null).Select(o => o.Id!.Value), cancellationToken);
			string? Owner(int? id) => id is int value ? names.GetValueOrDefault(value) : null;

			return new SalesPipelineReportDto
			{
				Count = totals?.Count ?? 0, Hot = totals?.Hot ?? 0, AverageFleet = (int)Math.Round(totals?.Fleet ?? 0d), Value = totals?.Value ?? 0m, OpenOpportunities = openCount,
				BySource = sources.OrderByDescending(s => s.Count).Select(s => new SalesReportGroupDto { Id = s.SourceId, Name = s.Source ?? "Not set", Count = s.Count, Value = s.Value }).ToList(),
				ByTemperature = temperatures.OrderBy(t => t.Id).Select(t => new SalesReportGroupDto { Id = t.Id, Name = temperatureNames.GetValueOrDefault(t.Id) ?? "", Count = t.Count, Value = t.Value }).ToList(),
				ByOwner = owners.OrderByDescending(o => o.Count).Select(o => new SalesReportGroupDto { Id = o.Id, Name = Owner(o.Id) ?? "Unassigned", Count = o.Count, Value = o.Value }).ToList(),
				Items = found.Select(f => new SalesReportEntryDto
				{
					Id = f.Row.Id, CompanyName = f.Row.CompanyName, Source = f.Row.Source, TemperatureId = f.Row.TemperatureId, OwnerName = Owner(f.Row.OwnerUserId), FleetVehicles = f.Row.Fleet,
					EstimatedValue = f.Row.Value, Added = f.Row.Added, OpenOpportunities = f.Open,
				}).ToList(),
				PageSize = PageSize,
			};
		}

		public async Task<SalesActivityReportDto> ActivityAsync(int companyId, int userId, SalesReportQuery query, CancellationToken cancellationToken)
		{
			var zone = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, time.GetUtcNow(), out _);
			bool Usable(DateOnly? d) => d is { Year: >= 2000 and <= 2099 };
			var to = Usable(query.To) ? query.To!.Value : today;
			var from = Usable(query.From) ? query.From!.Value : to.AddDays(1 - DefaultDays);
			var start = SalesQueries.StartOfDay(zone, from);
			var end = SalesQueries.StartOfDay(zone, to.AddDays(1));

			var rows = SalesQueries.Activities(repository, companyId, userId)
				.Where(a => a.StatusId == ActivityStatus.Completed && (a.CompletedAt ?? a.StartAt) >= start && (a.CompletedAt ?? a.StartAt) < end);
			var types = await rows.GroupBy(a => a.TypeId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			var people = await rows.GroupBy(a => a.AssignedToUserId ?? a.CreatedByUserId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			var typeNames = await repository.GetQueryable<db_model.Contacts.ActivityType>().AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);

			var page = Math.Clamp(query.Page, 1, 1_000_000);
			var found = await (from a in rows
							   join c in repository.GetQueryable<Company>().AsNoTracking() on a.CompanyId equals (int?)c.Id
							   orderby (a.CompletedAt ?? a.StartAt) descending, a.Id descending
							   select new { a.Id, At = a.CompletedAt ?? a.StartAt, a.TypeId, a.Subject, CompanyName = c.Name, Person = a.AssignedToUserId ?? a.CreatedByUserId })
				.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, people.Where(p => p.Id != null).Select(p => p.Id!.Value), cancellationToken);
			string? Name(int? id) => id is int value ? names.GetValueOrDefault(value) : null;
			int Of(params short[] ids) => types.Where(t => ids.Contains(t.Id)).Sum(t => t.Count);

			return new SalesActivityReportDto
			{
				From = from, To = to, Total = types.Sum(t => t.Count),
				Calls = Of(db_model.Contacts.ActivityType.CallComplete, db_model.Contacts.ActivityType.CallAttempt, db_model.Contacts.ActivityType.CallVoicemail),
				Meetings = Of(db_model.Contacts.ActivityType.Meeting), People = people.Count(p => p.Id != null),
				ByType = types.OrderByDescending(t => t.Count).Select(t => new SalesReportGroupDto { Id = t.Id, Name = typeNames.GetValueOrDefault(t.Id) ?? "", Count = t.Count }).ToList(),
				ByPerson = people.OrderByDescending(p => p.Count).Select(p => new SalesReportGroupDto { Id = p.Id, Name = Name(p.Id) ?? "Unassigned", Count = p.Count }).ToList(),
				Items = found.Select(f => new SalesReportActivityDto { Id = f.Id, At = f.At, TypeId = f.TypeId, Subject = f.Subject, CompanyName = f.CompanyName, UserName = Name(f.Person) }).ToList(),
				PageSize = PageSize,
			};
		}

		public async Task<SalesPerformanceReportDto> PerformanceAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var deals = await opportunities.SummaryAsync(companyId, userId, cancellationToken);
			var quoteFigures = await quotes.SummaryAsync(companyId, userId, cancellationToken);
			var invoiceFigures = await overview.InvoiceSummaryAsync(companyId, userId, cancellationToken);
			var zone = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, time.GetUtcNow(), out _);
			var first = new DateOnly(today.Year, today.Month, 1).AddMonths(1 - Months);
			var bounds = Enumerable.Range(0, Months).Select(i => SalesQueries.StartOfDay(zone, first.AddMonths(i))).ToArray();
			var (b0, b1, b2, b3, b4, b5) = (bounds[0], bounds[1], bounds[2], bounds[3], bounds[4], bounds[5]);

			var all = SalesQueries.Opportunities(repository, companyId, userId);
			var won = all.Where(o => o.StageId == OpportunityStage.ClosedWon);
			var wonValue = await won.SumAsync(o => o.Amount, cancellationToken);
			var byMonth = await won.Where(o => o.ClosedAt >= b0)
				.GroupBy(o => o.ClosedAt >= b5 ? 5 : o.ClosedAt >= b4 ? 4 : o.ClosedAt >= b3 ? 3 : o.ClosedAt >= b2 ? 2 : o.ClosedAt >= b1 ? 1 : 0)
				.Select(g => new { g.Key, Count = g.Count(), Value = g.Sum(o => o.Amount) }).ToListAsync(cancellationToken);
			var stages = await all.Where(o => o.StageId < OpportunityStage.ClosedWon).GroupBy(o => o.StageId)
				.Select(g => new { Id = g.Key, Count = g.Count(), Value = g.Sum(o => o.Amount) }).ToListAsync(cancellationToken);
			var stageNames = await repository.GetQueryable<OpportunityStage>(s => s.Id < OpportunityStage.ClosedWon).AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.Name }).ToListAsync(cancellationToken);

			return new SalesPerformanceReportDto
			{
				OpenValue = deals.OpenValue, WeightedValue = deals.WeightedValue, Won = deals.WonCount, WonValue = wonValue, Lost = deals.LostCount, WinRate = deals.WinRate,
				AcceptedQuoteValue = quoteFigures.AcceptedValue, Collected = invoiceFigures.Collected, Outstanding = invoiceFigures.Outstanding,
				WonByMonth = Enumerable.Range(0, Months).Select(i =>
				{
					var month = byMonth.FirstOrDefault(m => m.Key == i);
					return new SalesMonthDto { Month = first.AddMonths(i), Count = month?.Count ?? 0, Value = month?.Value ?? 0m };
				}).ToList(),
				OpenByStage = stageNames.Select(s =>
				{
					var stage = stages.FirstOrDefault(x => x.Id == s.Id);
					return new SalesReportGroupDto { Id = s.Id, Name = s.Name, Count = stage?.Count ?? 0, Value = stage?.Value ?? 0m };
				}).ToList(),
			};
		}

		public async Task<SalesFunnelReportDto> FunnelAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var links = SalesVisibility.Links(repository, companyId, userId);
			var closed = SalesAccess.IsClosed(companyId);
			var entries = repository.GetQueryable<PipelineEntry>(e => !closed && e.OwnerCompanyId == companyId && links.Any(l => l.ContactCompanyId == e.CompanyId)).AsNoTracking();
			var deals = SalesQueries.Opportunities(repository, companyId, userId);
			var sales = SalesDocuments.Quotes(repository, companyId, userId).AsNoTracking();
			return new SalesFunnelReportDto
			{
				InPipeline = await entries.CountAsync(cancellationToken),
				LeadsAndCustomers = await entries.CountAsync(e => e.StageId == PipelineStage.Lead || e.StageId == PipelineStage.Customer, cancellationToken),
				Opportunities = await deals.CountAsync(cancellationToken),
				QuotesSent = await sales.CountAsync(d => d.StatusId != BillingDocumentStatus.Draft, cancellationToken),
				QuotesAccepted = await sales.CountAsync(d => d.StatusId == BillingDocumentStatus.Accepted, cancellationToken),
				Won = await deals.CountAsync(o => o.StageId == OpportunityStage.ClosedWon, cancellationToken),
			};
		}

		public async Task<List<SalesLeaderDto>> LeadersAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			if (SalesAccess.IsClosed(companyId)) return [];
			var members = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AsNoTracking().Select(m => m.UserId).ToListAsync(cancellationToken);
			var ids = await NoticeWriter.PeopleAsync(repository, companyId, members, cancellationToken);

			var deals = await SalesQueries.Opportunities(repository, companyId, userId).GroupBy(o => new { o.OwnerUserId, o.StageId })
				.Select(g => new { g.Key.OwnerUserId, g.Key.StageId, Count = g.Count(), Value = g.Sum(o => o.Amount) }).ToListAsync(cancellationToken);
			var accepted = await (from d in SalesDocuments.Quotes(repository, companyId, userId).AsNoTracking()
								  join i in repository.GetQueryable<SalesDocumentInfo>().AsNoTracking() on d.Id equals i.DocumentId
								  where d.StatusId == BillingDocumentStatus.Accepted
								  group d by i.OwnerUserId into g
								  select new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			var activities = await SalesQueries.Activities(repository, companyId, userId).Where(a => a.StatusId == ActivityStatus.Completed && (a.AssignedToUserId ?? a.CreatedByUserId) != null)
				.GroupBy(a => a.AssignedToUserId ?? a.CreatedByUserId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, ids, cancellationToken);

			return ids.Select(id => new SalesLeaderDto
			{
				UserId = id, Name = names.GetValueOrDefault(id) ?? "",
				WonValue = deals.Where(d => d.OwnerUserId == id && d.StageId == OpportunityStage.ClosedWon).Sum(d => d.Value),
				WonDeals = deals.Where(d => d.OwnerUserId == id && d.StageId == OpportunityStage.ClosedWon).Sum(d => d.Count),
				OpenValue = deals.Where(d => d.OwnerUserId == id && d.StageId < OpportunityStage.ClosedWon).Sum(d => d.Value),
				OpenDeals = deals.Where(d => d.OwnerUserId == id && d.StageId < OpportunityStage.ClosedWon).Sum(d => d.Count),
				AcceptedQuotes = accepted.GetValueOrDefault(id),
				Activities = activities.FirstOrDefault(a => a.Key == id)?.Count ?? 0,
			}).OrderByDescending(l => l.WonValue).ThenByDescending(l => l.OpenValue).ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();
		}
	}
}
