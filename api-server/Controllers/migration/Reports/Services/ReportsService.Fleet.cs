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

		/// <summary>Parts and labor of the completed orders, fuel and DEF of the card transactions, and the expenses that cannot be either of those a second time.</summary>
		private async Task<ReportTable> CostOfOwnershipAsync(Frame frame, CancellationToken cancellationToken)
		{
			var cells = new List<(DateOnly Month, int? AssetId, decimal Maintenance, decimal Fuel, decimal Other)>();
			var leftOut = 0m;
			short[] doubled = [ExpenseCategory.Fuel, ExpenseCategory.MaintenanceAndRepair, ExpenseCategory.Parts, ExpenseCategory.Tires];
			for (var month = new DateOnly(frame.From.Year, frame.From.Month, 1); month <= frame.To; month = month.AddMonths(1))
			{
				var first = month < frame.From ? frame.From : month;
				var last = month.AddMonths(1).AddDays(-1) > frame.To ? frame.To : month.AddMonths(1).AddDays(-1);
				var days = frame with { From = first, To = last };
				var start = days.Start;
				var before = days.Before;

				var orders = await FleetOrderReader.CompletedWithCost(repository, frame.CompanyId, start, before)
					.GroupBy(o => o.CompanyAssetId).Select(g => new { g.Key, Amount = g.Sum(o => (o.ActualParts ?? 0) + (o.ActualLabor ?? 0)) }).ToListAsync(cancellationToken);
				var fuel = await repository.GetQueryable<FleetFuelTransaction>(t => t.CompanyId == frame.CompanyId && t.PurchaseDate >= start && t.PurchaseDate < before).AsNoTracking()
					.GroupBy(t => t.CompanyAssetId).Select(g => new { g.Key, Amount = g.Sum(t => t.FuelAmount + t.DefAmount) }).ToListAsync(cancellationToken);
				var expenses = repository.GetQueryable<FleetExpense>(e => e.CompanyId == frame.CompanyId && e.ExpenseDate >= first && e.ExpenseDate <= last && e.StatusId != ExpenseStatus.Rejected).AsNoTracking();
				var counted = expenses.Where(e => !doubled.Contains(e.CategoryId));
				var links = repository.GetQueryable<FleetExpenseAsset>().AsNoTracking();
				var shares = await (from e in counted join l in links on e.Id equals l.ExpenseId group l.Share by l.CompanyAssetId into g select new { g.Key, Amount = g.Sum() }).ToListAsync(cancellationToken);
				var unlinked = await counted.Where(e => !links.Any(l => l.ExpenseId == e.Id)).SumAsync(e => e.Total, cancellationToken);
				leftOut += await expenses.Where(e => doubled.Contains(e.CategoryId)).SumAsync(e => e.Total, cancellationToken);

				cells.AddRange(orders.Select(o => (month, (int?)o.Key, o.Amount, 0m, 0m)));
				cells.AddRange(fuel.Select(f => (month, f.Key, 0m, f.Amount, 0m)));
				cells.AddRange(shares.Select(s => (month, (int?)s.Key, 0m, 0m, s.Amount)));
				if (unlinked != 0) cells.Add((month, null, 0m, 0m, unlinked));
			}

			var ids = cells.Where(c => c.AssetId != null).Select(c => c.AssetId!.Value).Distinct().ToList();
			var codes = await repository.GetQueryable<CompanyAsset>(a => a.CompanyId == frame.CompanyId && ids.Contains(a.Id)).AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.AssetCode, cancellationToken);
			var rows = cells.GroupBy(c => (c.Month, c.AssetId))
				.Select(g => (g.Key.Month, g.Key.AssetId, Asset: g.Key.AssetId is { } id ? codes.GetValueOrDefault(id) ?? $"Asset {id}" : "No asset",
					Maintenance: g.Sum(c => c.Maintenance), Fuel: g.Sum(c => c.Fuel), Other: g.Sum(c => c.Other)))
				.Where(r => r.Maintenance != 0 || r.Fuel != 0 || r.Other != 0)
				.OrderBy(r => r.Month).ThenBy(r => r.AssetId == null).ThenBy(r => r.Asset, StringComparer.OrdinalIgnoreCase).ToList();
			var maintenanceTotal = rows.Sum(r => r.Maintenance);
			var fuelTotal = rows.Sum(r => r.Fuel);
			var otherTotal = rows.Sum(r => r.Other);
			return new ReportTable
			{
				Columns = [new("month", "Month", "text"), new("asset", "Asset", "text"), new("maintenance", "Maintenance", "money", true), new("fuel", "Fuel", "money", true),
					new("other", "Other expenses", "money", true), new("total", "Total", "money", true)],
				Lines = rows.Select(r => new ReportLine($"{r.Month:yyyy-MM}-{r.AssetId}", null, [r.Month.ToString("yyyy-MM"), r.Asset, r.Maintenance, r.Fuel, r.Other, r.Maintenance + r.Fuel + r.Other])).ToList(),
				Figures = [Figure("Maintenance", maintenanceTotal, "money"), Figure("Fuel", fuelTotal, "money"), Figure("Other expenses", otherTotal, "money"),
					Figure("Total", maintenanceTotal + fuelTotal + otherTotal, "money")],
				Months = rows.GroupBy(r => r.Month).Select(g => new ReportMonthDto
				{
					Month = g.Key, Maintenance = g.Sum(r => r.Maintenance), Fuel = g.Sum(r => r.Fuel), Other = g.Sum(r => r.Other), Total = g.Sum(r => r.Maintenance + r.Fuel + r.Other),
				}).ToList(),
				Notes =
				[
					new() { Text = "Maintenance is the actual parts and labor of orders completed in the month. Fuel is the fuel and DEF of card transactions; other card amounts are not included. Other expenses are those that are not rejected." },
					new()
					{
						Text = $"Expenses in Fuel, Maintenance & repair, Parts and Tires come to {leftOut.ToString("N2", System.Globalization.CultureInfo.InvariantCulture)}. They are not in the total, because the same cost can also be an order or a card transaction.",
						Address = "/fleet-management/expenses",
					},
				],
			};
		}
	}
}
