using api_server.Assets;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.Controllers.Fleet.Services;
using api_server.FleetAssets;
using db_model.Assets;
using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using db_model.UserManagement;

namespace api_server.FleetManagement
{
	public sealed record OpenOrderQuery(string? Search, string? Sort, bool Descending, int? AssigneeUserId);

	/// <summary>The five reports of Fleet ▸ Technicians and the open orders. A period that does not exist answers null.</summary>
	public interface ITechnicianReportsService
	{
		Task<ProductivityReportDto?> ProductivityAsync(int companyId, int callerId, string? period, CancellationToken cancellationToken);
		Task<OwnershipReportDto> OwnershipAsync(int companyId, int callerId, CancellationToken cancellationToken);
		Task<OutOfServiceReportDto> OutOfServiceAsync(int companyId, int callerId, CancellationToken cancellationToken);
		Task<RepairSummaryDto?> RepairSummaryAsync(int companyId, int callerId, string? period, CancellationToken cancellationToken);
		Task<MaintenanceStatusDto?> MaintenanceStatusAsync(int companyId, int callerId, string? period, CancellationToken cancellationToken);
		/// <summary>One page of the open orders; all matching ones with <paramref name="page"/> null.</summary>
		Task<OpenOrderPageDto> OpenOrdersAsync(int companyId, int callerId, OpenOrderQuery query, int? page, CancellationToken cancellationToken);
	}

	public sealed class TechnicianReportsService(IRepository repository, IFleetAssetsService fleetAssets, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : ITechnicianReportsService
	{
		private const string Unassigned = "Unassigned";

		private sealed record Calendar(DateOnly Today, TimeZoneInfo Zone, Func<DateTime, DateOnly> DayOf);

		private async Task<Calendar> CalendarAsync(int companyId, CancellationToken cancellationToken)
		{
			var id = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			return new Calendar(CompanyToday.In(id, time.GetUtcNow(), out _), AuditLogRules.ZoneOf(id), instant => CompanyToday.DateOf(id, instant));
		}

		private IQueryable<FleetWorkOrder> Orders(api_server.OrgAccess.OrgReach reach) =>
			WorkOrderReach.Seen(access, reach, repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == reach.CompanyId)).AsNoTracking();

		private IQueryable<CompanyAsset> Assets(api_server.OrgAccess.OrgReach reach) =>
			access.Vehicles(reach, repository.GetQueryable<CompanyAsset>(a => a.CompanyId == reach.CompanyId)).AsNoTracking();

		private IQueryable<FleetWorkOrder> Open(api_server.OrgAccess.OrgReach reach) => Orders(reach).Where(o => o.StatusId != WorkOrderStatus.Completed && o.StatusId != WorkOrderStatus.Archived);

		public async Task<ProductivityReportDto?> ProductivityAsync(int companyId, int callerId, string? period, CancellationToken cancellationToken)
		{
			var calendar = await CalendarAsync(companyId, cancellationToken);
			if (TechnicianReportMath.Period(period, calendar.Today) is not { } days) return null;
			var from = AuditLogRules.StartOfDayUtc(days.From, calendar.Zone);
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var technicians = await TechnicianReader.TechniciansAsync(repository, companyId, null, cancellationToken, q => access.People(reach, q, u => (int?)u.Id));
			var completed = await TechnicianReader.CompletedAsync(repository, companyId, from, AuditLogRules.StartOfDayUtc(days.Before, calendar.Zone), cancellationToken, q => WorkOrderReach.Seen(access, reach, q));
			// A person report: orders of people outside the caller's level are left out of the rows and the total alike.
			if (!reach.IsAll)
			{
				var credited = completed.Where(o => o.CreditUserId != null).Select(o => o.CreditUserId!.Value).Distinct().ToList();
				var shownPeople = (await access.People(reach, repository.GetQueryable<User>(u => credited.Contains(u.Id)), u => (int?)u.Id).AsNoTracking().Select(u => u.Id).ToListAsync(cancellationToken)).ToHashSet();
				completed = completed.Where(o => o.CreditUserId == null || shownPeople.Contains(o.CreditUserId.Value)).ToList();
			}

			var assetIds = completed.Where(o => o.CategoryId != null).Select(o => o.AssetId).Distinct().ToList();
			var later = await Orders(reach).Where(o => o.CategoryId != null && assetIds.Contains(o.CompanyAssetId) && o.CreationDate > from)
				.Select(o => new LaterOrder(o.Id, o.CompanyAssetId, o.CategoryId!.Value, o.CreationDate)).ToListAsync(cancellationToken);
			var comebacks = TechnicianReportMath.Comebacks(completed, later, calendar.DayOf);

			var seenOpen = Open(reach);
			if (!reach.IsAll)
			{
				var persons = access.PersonIds(reach);
				var me = reach.UserId;
				seenOpen = seenOpen.Where(o => o.AssigneeUserId == null || o.AssigneeUserId == me || persons.Contains(o.AssigneeUserId.Value));
			}
			var open = (await seenOpen.GroupBy(o => o.AssigneeUserId).Select(g => new { UserId = g.Key, Count = g.Count() }).ToListAsync(cancellationToken));
			var openOf = open.Where(o => o.UserId != null).ToDictionary(o => o.UserId!.Value, o => o.Count);
			var openUnassigned = open.Where(o => o.UserId == null).Sum(o => o.Count);
			var ids = technicians.Select(t => t.UserId).Concat(completed.Where(o => o.CreditUserId != null).Select(o => o.CreditUserId!.Value)).Concat(openOf.Keys).Distinct().ToList();
			var names = await TechnicianReader.NamesAsync(repository, ids, cancellationToken);
			var byPerson = completed.ToLookup(o => o.CreditUserId);

			ProductivityRowDto Row(int? userId, string name, IReadOnlyCollection<CompletedOrder> orders, int incomplete)
			{
				var figures = TechnicianReportMath.Figures(orders, comebacks);
				return new ProductivityRowDto
				{
					UserId = userId, Name = name, Completed = figures.Completed, Incomplete = incomplete, AvgDays = figures.AvgDays, RepairCost = figures.RepairCost,
					LaborHours = figures.LaborHours, Comebacks = figures.Comebacks, FirstTimeFix = figures.FirstTimeFix,
				};
			}

			var rows = ids.Select(id => Row(id, names.GetValueOrDefault(id, "—"), byPerson[id].ToList(), openOf.GetValueOrDefault(id)))
				.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.UserId).ToList();
			var nobody = byPerson[null].ToList();
			if (nobody.Count > 0 || openUnassigned > 0) rows.Add(Row(null, Unassigned, nobody, openUnassigned));

			return new ProductivityReportDto
			{
				PeriodLabel = days.Label,
				ComebackDays = TechnicianReportMath.ComebackDays,
				Rows = rows,
				Total = Row(null, "Fleet Total", completed, open.Sum(o => o.Count)),
				OrdersWithoutCost = completed.Count(o => o.Cost == null),
				OrdersWithoutHours = completed.Count(o => o.ActualHours == null),
			};
		}

		public async Task<OwnershipReportDto> OwnershipAsync(int companyId, int callerId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var assets = await Assets(reach).Where(a => a.StatusId != AssetStatus.Sold)
				.Select(a => new
				{
					a.Id, a.AssetCode, a.Year, a.Make, a.Model, a.PurchasePrice, a.AcquisitionCost, a.StartingMeters, a.StartingEngineSeconds, a.ManualOdometerMeters, a.ManualEngineSeconds,
					a.MeterReadingDate,
				}).ToListAsync(cancellationToken);
			var readings = await fleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(ExcludeSold: true), cancellationToken);
			var costs = (await FleetOrderReader.Completed(repository, companyId, TechnicianReader.Ever, TechnicianReader.Never)
					.Select(o => new { o.CompanyAssetId, o.ActualParts, o.ActualLabor }).ToListAsync(cancellationToken))
				.ToLookup(o => o.CompanyAssetId, o => o.ActualParts == null && o.ActualLabor == null ? (decimal?)null : (o.ActualParts ?? 0) + (o.ActualLabor ?? 0));

			// The distance or time since the company has the asset; unknown without both readings or when they contradict each other.
			static double? Since(double? now, double? start) => now - start is { } value and >= 0 ? value : null;

			var rows = assets.OrderBy(a => a.AssetCode, StringComparer.OrdinalIgnoreCase).Select(a =>
			{
				var device = readings.ByAsset.GetValueOrDefault(a.Id);
				var orders = costs[a.Id].ToList();
				var purchase = a.PurchasePrice ?? a.AcquisitionCost;
				var maintenance = orders.Count == 0 ? 0 : TechnicianReportMath.Sum(orders);
				var total = purchase + maintenance;
				var distance = Since(AssetWarrantyRules.Choose(device?.OdometerMeters, device?.OdometerDate, a.ManualOdometerMeters, a.MeterReadingDate).Value, a.StartingMeters);
				var engine = Since(AssetWarrantyRules.Choose(device?.EngineSeconds, device?.EngineDate, a.ManualEngineSeconds, a.MeterReadingDate).Value, a.StartingEngineSeconds);
				return new OwnershipRowDto
				{
					AssetId = a.Id, AssetCode = a.AssetCode, Description = Describe(a.Year, a.Make, a.Model), Purchase = purchase, Maintenance = maintenance,
					OrdersWithoutCost = orders.Count(c => c == null), Total = total, DistanceMeters = distance, EngineSeconds = engine,
					CostPerKm = distance > 0 ? (double?)total / (distance / 1000) : null,
					CostPerHour = engine > 0 ? (double?)total / (engine / 3600) : null,
				};
			}).ToList();

			var withDistance = rows.Where(r => r.Total != null && r.DistanceMeters > 0).ToList();
			var withHours = rows.Where(r => r.Total != null && r.EngineSeconds > 0).ToList();
			return new OwnershipReportDto
			{
				Rows = rows,
				Purchase = TechnicianReportMath.Sum(rows.Select(r => r.Purchase)),
				Maintenance = TechnicianReportMath.Sum(rows.Select(r => r.Maintenance)),
				Total = TechnicianReportMath.Sum(rows.Select(r => r.Total)),
				CostPerKm = withDistance.Count == 0 ? null : (double)withDistance.Sum(r => r.Total!.Value) / (withDistance.Sum(r => r.DistanceMeters!.Value) / 1000),
				CostPerHour = withHours.Count == 0 ? null : (double)withHours.Sum(r => r.Total!.Value) / (withHours.Sum(r => r.EngineSeconds!.Value) / 3600),
				AssetsWithoutPrice = rows.Count(r => r.Purchase == null),
				AssetsWithoutMaintenance = rows.Count(r => r.Maintenance == null),
				AssetsWithoutDistance = rows.Count(r => r.DistanceMeters == null),
				AssetsWithoutHours = rows.Count(r => r.EngineSeconds == null),
			};
		}

		public async Task<OutOfServiceReportDto> OutOfServiceAsync(int companyId, int callerId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var assets = Assets(reach);
			var marks = await (from p in repository.GetQueryable<FleetWorkOrderOutOfService>(p => p.EndDate == null).AsNoTracking()
				join o in Orders(reach) on p.WorkOrderId equals o.Id
				join a in assets on o.CompanyAssetId equals a.Id
				select new { p.StartDate, o.Id, o.Number, o.Title, o.PriorityId, AssetId = a.Id, a.AssetCode, a.Year, a.Make, a.Model }).ToListAsync(cancellationToken);
			var calendar = await CalendarAsync(companyId, cancellationToken);
			return new OutOfServiceReportDto
			{
				Rows = marks.GroupBy(m => m.AssetId).Select(g =>
				{
					var first = g.First();
					var since = g.Min(m => m.StartDate);
					return new OutOfServiceRowDto
					{
						AssetId = g.Key, AssetCode = first.AssetCode, Description = Describe(first.Year, first.Make, first.Model), Since = since,
						DaysOut = Math.Max(0, calendar.Today.DayNumber - calendar.DayOf(since).DayNumber), PriorityId = g.Max(m => m.PriorityId),
						Orders = g.DistinctBy(m => m.Id).OrderBy(m => m.Number).Select(m => new OutOfServiceOrderDto { Id = m.Id, Number = m.Number, Title = m.Title, PriorityId = m.PriorityId }).ToList(),
					};
				}).OrderByDescending(r => r.DaysOut).ThenBy(r => r.AssetCode, StringComparer.OrdinalIgnoreCase).ToList(),
			};
		}

		public async Task<RepairSummaryDto?> RepairSummaryAsync(int companyId, int callerId, string? period, CancellationToken cancellationToken)
		{
			var calendar = await CalendarAsync(companyId, cancellationToken);
			if (TechnicianReportMath.Period(period, calendar.Today) is not { } days) return null;
			var before = AuditLogRules.StartOfDayUtc(days.Before, calendar.Zone);
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var completed = await TechnicianReader.CompletedAsync(repository, companyId, AuditLogRules.StartOfDayUtc(days.From, calendar.Zone), before, cancellationToken, q => WorkOrderReach.Seen(access, reach, q));
			var lastDay = days.Before.AddDays(-1);
			var firstMonth = new DateOnly(lastDay.Year, lastDay.Month, 1).AddMonths(-5);
			var trend = (await WorkOrderReach.Seen(access, reach, FleetOrderReader.Completed(repository, companyId, AuditLogRules.StartOfDayUtc(firstMonth, calendar.Zone), before))
					.Select(o => new { o.CategoryId, o.CompletedDate }).ToListAsync(cancellationToken))
				.Select(o => (o.CategoryId, Day: calendar.DayOf(o.CompletedDate!.Value))).Select(o => (o.CategoryId, Month: new DateOnly(o.Day.Year, o.Day.Month, 1))).ToList();
			var perCategory = trend.GroupBy(o => (o.CategoryId, o.Month)).ToDictionary(g => g.Key, g => g.Count());
			var perMonth = trend.GroupBy(o => o.Month).ToDictionary(g => g.Key, g => g.Count());
			List<RepairMonthDto> Months(Func<DateOnly, int> count) =>
				Enumerable.Range(0, 6).Select(i => firstMonth.AddMonths(i)).Select(m => new RepairMonthDto { Month = m, Completed = count(m) }).ToList();
			var common = TechnicianReportMath.MostCommon(completed);

			RepairRowDto Row(short? category, IReadOnlyCollection<CompletedOrder> orders) => new()
			{
				CategoryId = category, Repairs = orders.Count, ActualCost = TechnicianReportMath.Sum(orders.Select(o => o.Cost)), WithoutCost = orders.Count(o => o.Cost == null),
				EstimatedHours = TechnicianReportMath.Sum(orders.Select(o => o.EstimatedHours)), WithoutEstimate = orders.Count(o => o.EstimatedHours == null),
				IsMostCommon = category is { } c && common.Contains(c),
			};

			var total = Row(null, completed);
			total.Months = Months(m => perMonth.GetValueOrDefault(m));

			return new RepairSummaryDto
			{
				PeriodLabel = days.Label,
				Rows = completed.GroupBy(o => o.CategoryId).Select(g =>
					{
						var row = Row(g.Key, g.ToList());
						row.Months = Months(m => perCategory.GetValueOrDefault((g.Key, m)));
						return row;
					})
					.OrderBy(r => r.CategoryId == null).ThenByDescending(r => r.Repairs).ThenBy(r => r.CategoryId).ToList(),
				Total = total,
			};
		}

		public async Task<MaintenanceStatusDto?> MaintenanceStatusAsync(int companyId, int callerId, string? period, CancellationToken cancellationToken)
		{
			var calendar = await CalendarAsync(companyId, cancellationToken);
			if (TechnicianReportMath.Period(period, calendar.Today) is not { } days) return null;
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var created = await Open(reach).Select(o => o.CreationDate).ToListAsync(cancellationToken);
			return new MaintenanceStatusDto
			{
				PeriodLabel = days.Label,
				OpenNow = created.Count,
				Closed = await WorkOrderReach.Seen(access, reach, FleetOrderReader.Completed(repository, companyId, AuditLogRules.StartOfDayUtc(days.From, calendar.Zone), AuditLogRules.StartOfDayUtc(days.Before, calendar.Zone)))
					.CountAsync(cancellationToken),
				AverageDaysOpen = created.Count == 0 ? null : TechnicianReportMath.Round(created.Average(c => (double)DaysOpen(calendar, c))),
			};
		}

		public async Task<OpenOrderPageDto> OpenOrdersAsync(int companyId, int callerId, OpenOrderQuery query, int? page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var assets = Assets(reach);
			// Only the columns of the list; several thousand rows are filtered and sorted here.
			var orders = await (from o in Open(reach)
				join a in assets on o.CompanyAssetId equals a.Id
				select new { o.Id, o.Number, a.AssetCode, o.Title, o.AssigneeUserId, o.StatusId, o.PriorityId, o.CreationDate }).ToListAsync(cancellationToken);
			var names = await TechnicianReader.NamesAsync(repository, orders.Where(o => o.AssigneeUserId != null).Select(o => o.AssigneeUserId!.Value).Distinct().ToList(), cancellationToken);
			var calendar = await CalendarAsync(companyId, cancellationToken);

			IEnumerable<OpenOrderRowDto> rows = orders.Select(o => new OpenOrderRowDto
			{
				Id = o.Id, Number = o.Number, AssetCode = o.AssetCode, Title = o.Title, AssigneeUserId = o.AssigneeUserId,
				Technician = o.AssigneeUserId is { } id ? names.GetValueOrDefault(id) : null, StatusId = o.StatusId, PriorityId = o.PriorityId, DaysOpen = DaysOpen(calendar, o.CreationDate),
			});
			// 0 is the orders without an assignee.
			if (query.AssigneeUserId is { } assignee) rows = rows.Where(r => (r.AssigneeUserId ?? 0) == assignee);
			var search = WorkOrderRules.Text(query.Search);
			if (search != null)
			{
				if (search.Length > TechnicianLimits.Search) search = search[..TechnicianLimits.Search];
				bool Has(string? value) => value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
				rows = rows.Where(r => Has($"WO-{r.Number}") || Has(r.AssetCode) || Has(r.Title) || Has(r.Technician));
			}

			var text = StringComparer.OrdinalIgnoreCase;
			IOrderedEnumerable<OpenOrderRowDto> Sorted<TKey>(Func<OpenOrderRowDto, TKey> key, IComparer<TKey>? comparer = null) =>
				query.Descending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer);
			var sorted = query.Sort switch
			{
				"number" => Sorted(r => r.Number),
				"asset" => Sorted(r => r.AssetCode, text),
				"title" => Sorted(r => r.Title, text),
				"technician" => Sorted(r => r.Technician ?? "", text),
				"status" => Sorted(r => r.StatusId),
				"priority" => Sorted(r => r.PriorityId),
				"days" => Sorted(r => r.DaysOpen),
				_ => rows.OrderByDescending(r => r.DaysOpen),
			};
			var all = sorted.ThenBy(r => r.Number).ToList();
			return new OpenOrderPageDto
			{
				Items = page is { } p ? all.Skip((int)Math.Min(int.MaxValue, (long)(Math.Max(p, 1) - 1) * TechnicianLimits.PageSize)).Take(TechnicianLimits.PageSize).ToList() : all,
				TotalMatching = all.Count,
				PageSize = TechnicianLimits.PageSize,
				Assignees = names.Select(n => new TechnicianNameDto { UserId = n.Key, Name = n.Value }).OrderBy(n => n.Name, text).ToList(),
			};
		}

		private static int DaysOpen(Calendar calendar, DateTime created) => Math.Max(0, calendar.Today.DayNumber - calendar.DayOf(created).DayNumber);

		private static string? Describe(int? year, string? make, string? model) =>
			WorkOrderRules.Text(string.Join(' ', new[] { year?.ToString(), make, model }.Where(v => !string.IsNullOrWhiteSpace(v))));
	}
}
