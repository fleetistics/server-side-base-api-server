using api_server.FleetManagement;
using api_server.AuditLogs;
using api_server.FleetAssets;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.Reports
{
	public sealed partial class ReportsService
	{
		private const string OrdersPage = "/fleet-management/work-orders";
		private static readonly string[] Priorities = ["Low", "Medium", "High", "Critical"];
		private static readonly (short Id, string Name, string Key)[] OpenStatuses =
			[(WorkOrderStatus.Draft, "Draft", "draft"), (WorkOrderStatus.Approved, "Approved", "approved"), (WorkOrderStatus.InProgress, "In Progress", "inProgress"), (WorkOrderStatus.OnHold, "On Hold", "onHold")];

		private static string Order(int number) => $"WO-{number}";

		private async Task<ReportTable> OutOfServiceAsync(Frame frame, CancellationToken cancellationToken)
		{
			var open = await (from p in repository.GetQueryable<FleetWorkOrderOutOfService>(p => p.EndDate == null).AsNoTracking()
				join o in WorkOrderReach.Seen(access, frame.Reach, repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == frame.CompanyId)).AsNoTracking() on p.WorkOrderId equals o.Id
				join a in repository.GetQueryable<CompanyAsset>().AsNoTracking() on o.CompanyAssetId equals a.Id
				join t in repository.GetQueryable<AssetType>().AsNoTracking() on a.AssetTypeId equals t.Id
				join u in repository.GetQueryable<User>().AsNoTracking() on o.AssigneeUserId equals (int?)u.Id into users
				from u in users.DefaultIfEmpty()
				orderby p.StartDate, p.Id
				select new { p.Id, p.StartDate, OrderId = o.Id, o.Number, o.Title, o.PriorityId, AssetId = a.Id, a.AssetCode, a.Year, a.Make, a.Model, Type = t.Name, Assignee = u == null ? null : u.DisplayName }).ToListAsync(cancellationToken);
			// The dashboard's own figure.
			var assets = (await maintenance.DashboardAsync(frame.CompanyId, frame.UserId, cancellationToken)).AssetsOutOfService;
			int DaysOut(DateTime since) => Math.Max(0, frame.Today.DayNumber - frame.DayOf(since).DayNumber);
			// Per asset an outage counts from its earliest open mark, as on the technicians' Out of Service report.
			var perAsset = open.GroupBy(r => r.AssetId).Select(g => DaysOut(g.Min(r => r.StartDate))).ToList();
			int? longest = perAsset.Count == 0 ? null : perAsset.Max();
			var lines = open.Select(r => new ReportLine(r.Id.ToString(), $"{OrdersPage}?open={r.OrderId}",
				[r.AssetCode, r.Type, FleetAssetRow.NameOf(r.Year, r.Make, r.Model), Order(r.Number), r.Title, r.StartDate, DaysOut(r.StartDate), Priorities[r.PriorityId - 1], r.Assignee])
			{
				Keys = new[] { r.PriorityId >= 3 ? "high" : null, DaysOut(r.StartDate) == longest ? "longest" : null }.OfType<string>().ToArray(),
			}).ToList();
			return new ReportTable
			{
				Columns = [new("asset", "Asset", "text"), new("type", "Type", "text"), new("description", "Description", "text"), new("order", "Order", "text"), new("title", "Title", "text"),
					new("since", "Out since", "time"), new("days", "Days", "number"), new("priority", "Priority", "text"), new("assignee", "Assignee", "text")],
				Lines = lines,
				Figures =
				[
					Figure("Assets", assets, address: "/fleet-management/maintenance"),
					Figure("High or critical", lines, "high"),
					new() { Label = "Average days out", Value = perAsset.Count == 0 ? null : decimal.Round((decimal)perAsset.Average(), 1, MidpointRounding.AwayFromZero), Kind = "number" },
					new() { Label = "Longest outage", Value = longest, Kind = "number", Key = "longest" },
				],
			};
		}

		private async Task<ReportTable> MaintenanceStatusAsync(Frame frame, CancellationToken cancellationToken)
		{
			var orders = await workOrders.OpenAsync(frame.CompanyId, frame.UserId, cancellationToken);
			var summary = await workOrders.SummaryAsync(frame.CompanyId, frame.UserId, cancellationToken);
			var monthStart = AuditLogRules.StartOfDayUtc(new DateOnly(frame.Today.Year, frame.Today.Month, 1), frame.Zone);
			var completedThisMonth = await WorkOrderReach.Seen(access, frame.Reach, FleetOrderReader.Completed(repository, frame.CompanyId, monthStart, AuditLogRules.StartOfDayUtc(frame.Today.AddDays(1), frame.Zone))).CountAsync(cancellationToken);
			var ages = orders.Select(o => frame.Today.DayNumber - frame.DayOf(o.CreationDate).DayNumber).ToList();
			var table = new ReportTable
			{
				Columns = [new("number", "Order", "text"), new("asset", "Asset", "text"), new("title", "Title", "text"), new("status", "Status", "text"), new("priority", "Priority", "text"),
					new("assignee", "Assignee", "text"), new("due", "Due", "date"), new("age", "Age (days)", "number"), new("outOfService", "Out of service", "text")],
				Lines = orders.Select(o => new ReportLine(o.Id.ToString(), $"{OrdersPage}?open={o.Id}",
					[Order(o.Number), o.AssetCode, o.Title, OpenStatuses.First(s => s.Id == o.StatusId).Name, Priorities[o.PriorityId - 1], o.AssigneeName, o.DueDate,
						frame.Today.DayNumber - frame.DayOf(o.CreationDate).DayNumber, o.IsOutOfService ? "Yes" : "No"])
				{
					Keys = o.IsOutOfService ? ["oos"] : [],
				}).ToList(),
				Figures = OpenStatuses.Select(s => Figure(s.Name, summary.Statuses.First(c => c.StatusId == s.Id).Count, address: $"{OrdersPage}?status={s.Key}")).ToList(),
			};
			table.Figures.Add(Figure("Completed this month", completedThisMonth));
			table.Figures.Add(new() { Label = "Average order age", Value = ages.Count == 0 ? null : decimal.Round((decimal)ages.Average(), 1, MidpointRounding.AwayFromZero), Kind = "number" });
			table.Figures.Add(Figure("Out of service", table.Lines, "oos"));
			return table;
		}

		/// <summary>Orders, parts, labor and total per asset over the given expense lines, highest first. The columns are found by their keys.</summary>
		private static List<ReportGroupDto> ByAsset(List<ReportColumn> columns, List<ReportLine> lines)
		{
			int At(string key) => columns.FindIndex(c => c.Key == key);
			var (asset, parts, labor) = (At("asset"), At("parts"), At("labor"));
			return lines.GroupBy(l => (string)l.Values[asset]!).Select(g =>
			{
				var part = g.Sum(l => (decimal?)l.Values[parts] ?? 0);
				var work = g.Sum(l => (decimal?)l.Values[labor] ?? 0);
				return new ReportGroupDto { Name = g.Key, Orders = g.Count(), Parts = part, Labor = work, Total = part + work };
			}).OrderByDescending(g => g.Total).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
		}

		private async Task<ReportTable> MaintenanceExpenseAsync(Frame frame, CancellationToken cancellationToken)
		{
			var orders = await (from o in WorkOrderReach.Seen(access, frame.Reach, FleetOrderReader.Completed(repository, frame.CompanyId, frame.Start, frame.Before))
				join a in repository.GetQueryable<CompanyAsset>().AsNoTracking() on o.CompanyAssetId equals a.Id
				orderby o.CompletedDate, o.Id
				select new { o.Id, o.Number, a.AssetCode, o.Title, o.CreationDate, o.CompletedDate, o.ActualParts, o.ActualLabor }).ToListAsync(cancellationToken);
			// The person an order counts for, as on Fleet > Technicians.
			var credit = (await TechnicianReader.CompletedAsync(repository, frame.CompanyId, frame.Start, frame.Before, cancellationToken, q => WorkOrderReach.Seen(access, frame.Reach, q))).ToDictionary(o => o.Id, o => o.CreditUserId);
			var names = await TechnicianReader.NamesAsync(repository, credit.Values.OfType<int>().Distinct().ToList(), cancellationToken);
			var lines = orders.Select(o =>
			{
				var completed = frame.DayOf(o.CompletedDate!.Value);
				decimal? total = o.ActualParts == null && o.ActualLabor == null ? null : (o.ActualParts ?? 0) + (o.ActualLabor ?? 0);
				return new ReportLine(o.Id.ToString(), $"{OrdersPage}?open={o.Id}",
					[Order(o.Number), o.AssetCode, o.Title, credit.GetValueOrDefault(o.Id) is { } person ? names.GetValueOrDefault(person) : null, completed, completed.DayNumber - frame.DayOf(o.CreationDate).DayNumber, o.ActualParts, o.ActualLabor, total])
				{
					Keys = total == null ? ["no-costs"] : [],
				};
			}).ToList();
			return new ReportTable
			{
				Columns = [new("number", "Order", "text"), new("asset", "Asset", "text"), new("title", "Title", "text"), new("technician", "Technician", "text"), new("completed", "Completed", "date"), new("daysOpen", "Days open", "number"),
					new("parts", "Parts", "money", true), new("labor", "Labor", "money", true), new("total", "Total", "money", true)],
				Lines = lines,
				Figures =
				[
					Figure("Completed orders", lines, ReportTable.AllLines),
					Figure("Without actual costs", lines, "no-costs"),
					Figure("Total cost", orders.Sum(o => (o.ActualParts ?? 0) + (o.ActualLabor ?? 0)), "money"),
					Figure("Assets serviced", orders.Select(o => o.AssetCode).Distinct().Count()),
					new() { Label = "Average days open", Value = orders.Count == 0 ? null : decimal.Round((decimal)orders.Average(o => frame.DayOf(o.CompletedDate!.Value).DayNumber - frame.DayOf(o.CreationDate).DayNumber), 1, MidpointRounding.AwayFromZero), Kind = "number" },
				],
				ByAsset = ByAsset,
			};
		}
	}
}
