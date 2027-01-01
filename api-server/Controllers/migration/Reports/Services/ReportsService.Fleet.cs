using api_server.FleetManagement;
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
				join o in repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == frame.CompanyId).AsNoTracking() on p.WorkOrderId equals o.Id
				join a in repository.GetQueryable<CompanyAsset>().AsNoTracking() on o.CompanyAssetId equals a.Id
				join u in repository.GetQueryable<User>().AsNoTracking() on o.AssigneeUserId equals (int?)u.Id into users
				from u in users.DefaultIfEmpty()
				orderby p.StartDate, p.Id
				select new { p.Id, p.StartDate, OrderId = o.Id, o.Number, o.Title, o.PriorityId, a.AssetCode, Assignee = u == null ? null : u.DisplayName }).ToListAsync(cancellationToken);
			// The dashboard's own figure.
			var assets = (await maintenance.DashboardAsync(frame.CompanyId, cancellationToken)).AssetsOutOfService;
			return new ReportTable
			{
				Columns = [new("asset", "Asset", "text"), new("order", "Order", "text"), new("title", "Title", "text"), new("since", "Out since", "time"), new("days", "Days", "number"),
					new("priority", "Priority", "text"), new("assignee", "Assignee", "text")],
				Lines = open.Select(r => new ReportLine(r.Id.ToString(), $"{OrdersPage}?open={r.OrderId}",
					[r.AssetCode, Order(r.Number), r.Title, r.StartDate, frame.Today.DayNumber - frame.DayOf(r.StartDate).DayNumber, Priorities[r.PriorityId - 1], r.Assignee])).ToList(),
				Figures = [Figure("Assets", assets, address: "/fleet-management/maintenance")],
			};
		}

		private async Task<ReportTable> MaintenanceStatusAsync(Frame frame, CancellationToken cancellationToken)
		{
			var orders = await workOrders.OpenAsync(frame.CompanyId, cancellationToken);
			var summary = await workOrders.SummaryAsync(frame.CompanyId, cancellationToken);
			return new ReportTable
			{
				Columns = [new("number", "Order", "text"), new("asset", "Asset", "text"), new("title", "Title", "text"), new("status", "Status", "text"), new("priority", "Priority", "text"),
					new("assignee", "Assignee", "text"), new("due", "Due", "date"), new("age", "Age (days)", "number"), new("outOfService", "Out of service", "text")],
				Lines = orders.Select(o => new ReportLine(o.Id.ToString(), $"{OrdersPage}?open={o.Id}",
					[Order(o.Number), o.AssetCode, o.Title, OpenStatuses.First(s => s.Id == o.StatusId).Name, Priorities[o.PriorityId - 1], o.AssigneeName, o.DueDate,
						frame.Today.DayNumber - frame.DayOf(o.CreationDate).DayNumber, o.IsOutOfService ? "Yes" : "No"])).ToList(),
				Figures = OpenStatuses.Select(s => Figure(s.Name, summary.Statuses.First(c => c.StatusId == s.Id).Count, address: $"{OrdersPage}?status={s.Key}")).ToList(),
			};
		}

		private async Task<ReportTable> MaintenanceExpenseAsync(Frame frame, CancellationToken cancellationToken)
		{
			var orders = await (from o in FleetOrderReader.Completed(repository, frame.CompanyId, frame.Start, frame.Before)
				join a in repository.GetQueryable<CompanyAsset>().AsNoTracking() on o.CompanyAssetId equals a.Id
				orderby o.CompletedDate, o.Id
				select new { o.Id, o.Number, a.AssetCode, o.Title, o.CreationDate, o.CompletedDate, o.ActualParts, o.ActualLabor }).ToListAsync(cancellationToken);
			var lines = orders.Select(o =>
			{
				var completed = frame.DayOf(o.CompletedDate!.Value);
				decimal? total = o.ActualParts == null && o.ActualLabor == null ? null : (o.ActualParts ?? 0) + (o.ActualLabor ?? 0);
				return new ReportLine(o.Id.ToString(), $"{OrdersPage}?open={o.Id}",
					[Order(o.Number), o.AssetCode, o.Title, completed, completed.DayNumber - frame.DayOf(o.CreationDate).DayNumber, o.ActualParts, o.ActualLabor, total])
				{
					Keys = total == null ? ["no-costs"] : [],
				};
			}).ToList();
			return new ReportTable
			{
				Columns = [new("number", "Order", "text"), new("asset", "Asset", "text"), new("title", "Title", "text"), new("completed", "Completed", "date"), new("daysOpen", "Days open", "number"),
					new("parts", "Parts", "money", true), new("labor", "Labor", "money", true), new("total", "Total", "money", true)],
				Lines = lines,
				Figures =
				[
					Figure("Completed orders", lines, ReportTable.AllLines),
					Figure("Without actual costs", lines, "no-costs"),
					Figure("Total cost", orders.Sum(o => (o.ActualParts ?? 0) + (o.ActualLabor ?? 0)), "money"),
				],
			};
		}
	}
}
