using api_server.BillingManagement;
using api_server.Jobs;
using api_server.ScheduledReports;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Inventory;
using db_model.Kiosk;
using Microsoft.EntityFrameworkCore;

namespace api_server.Reports
{
	public sealed partial class ReportsService
	{
		private const string InvoicesPage = "/admin/billing/invoices";
		private const string StockPage = "/inventory/stock";

		/// <summary>The open invoices of the Invoices page, per account, by how long past due.</summary>
		private async Task<ReportTable> ReceivableAgingAsync(Frame frame, CancellationToken cancellationToken)
		{
			var today = frame.Today;
			var first = today.AddDays(-DocumentRules.AgeFirstDays);
			var second = today.AddDays(-DocumentRules.AgeSecondDays);
			var third = today.AddDays(-DocumentRules.AgeThirdDays);
			var accounts = await BillingBalanceReader.Open(repository.GetQueryable<BillingDocument>().AsNoTracking(), frame.CompanyId)
				.GroupBy(d => d.BuyerCompanyId).Select(g => new
				{
					g.Key,
					Total = g.Sum(d => d.Total - d.PaidAmount - d.WrittenOffAmount),
					PastDue = g.Sum(d => d.DueDate < today ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
					First = g.Sum(d => d.DueDate < today && d.DueDate >= first ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
					Second = g.Sum(d => d.DueDate < first && d.DueDate >= second ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
					Third = g.Sum(d => d.DueDate < second && d.DueDate >= third ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
					Older = g.Sum(d => d.DueDate < third ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
				}).ToListAsync(cancellationToken);
			var ids = accounts.Select(a => (int?)a.Key).ToList();
			var companies = await repository.GetQueryable<Company>(c => ids.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Name }).ToListAsync(cancellationToken);
			var names = companies.ToDictionary(c => c.Id, c => c.Name);
			var rows = accounts.Select(a => (Id: (int?)a.Key, Name: ((int?)a.Key is { } buyer ? names.GetValueOrDefault(buyer) : null) ?? "Unknown account", a)).OrderByDescending(r => r.a.Total).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase);
			return new ReportTable
			{
				Columns = [new("account", "Account", "text"), new("current", "Current", "money", true), new("days30", $"1-{DocumentRules.AgeFirstDays}", "money", true),
					new("days60", $"{DocumentRules.AgeFirstDays + 1}-{DocumentRules.AgeSecondDays}", "money", true), new("days90", $"{DocumentRules.AgeSecondDays + 1}-{DocumentRules.AgeThirdDays}", "money", true),
					new("older", $"Over {DocumentRules.AgeThirdDays}", "money", true), new("total", "Total", "money", true)],
				Lines = rows.Select(r => new ReportLine(r.Id?.ToString() ?? "", $"{InvoicesPage}?q={Uri.EscapeDataString(r.Name)}",
					[r.Name, r.a.Total - r.a.PastDue, r.a.First, r.a.Second, r.a.Third, r.a.Older, r.a.Total])).ToList(),
				Figures = [Figure("Outstanding", accounts.Sum(a => a.Total), "money", InvoicesPage), Figure("Past due", accounts.Sum(a => a.PastDue), "money", $"{InvoicesPage}?status=past-due")],
			};
		}

		private async Task<ReportTable> JobCompletionAsync(Frame frame, CancellationToken cancellationToken)
		{
			var (jobs, moves, names) = await JobProgressReader.LoadAsync(repository, frame.CompanyId, frame.From, frame.To, cancellationToken);
			var now = time.GetUtcNow().UtcDateTime;
			var rows = jobs.Select(j =>
			{
				var day = j.PlannedDate!.Value;
				var planned = j.PlannedTime is { } at ? ReportTimes.ToUtc(day, at, frame.Zone) : (DateTime?)null;
				return (Job: j, Day: day, Progress: JobProgress.Evaluate(j.StepId, planned, j.DurationMinutes, moves[j.Id], now));
			}).ToList();
			return new ReportTable
			{
				Columns = [new("number", "Job", "text"), new("title", "Title", "text"), new("customer", "Customer", "text"), new("assignee", "Assignee", "text"), new("planned", "Planned", "time"),
					new("started", "Started", "time"), new("ended", "Ended", "time"), new("onSite", "Time on site (h)", "hours", true), new("variance", "Variance (min)", "number"), new("status", "Status", "text")],
				Lines = rows.Select(r =>
				{
					var p = r.Progress;
					object? onSite = p is { ActualStart: { } start, ActualEnd: { } end } ? Math.Round((decimal)(end - start).TotalHours, 2) : null;
					return new ReportLine(r.Job.Id.ToString(), $"/jobs/progress?day={r.Day:yyyy-MM-dd}&job={r.Job.Id}",
						[$"JOB-{r.Job.Number}", r.Job.Title, r.Job.CompanyName ?? r.Job.ContactName, r.Job.AssigneeUserId is { } user ? names.GetValueOrDefault(user) : null,
							p.PlannedStart is { } planned ? planned : r.Day, p.ActualStart, p.ActualEnd, onSite, p.VarianceMinutes, p.Status]);
				}).ToList(),
				Figures =
				[
					Figure("Jobs", rows.Count),
					Figure("Completed", rows.Count(r => r.Progress.Phase == ProgressPhase.Done)),
					Figure("Finished late", rows.Count(r => r.Progress.Phase == ProgressPhase.Done && r.Progress.Tone == ProgressTone.Red)),
				],
			};
		}

		private static readonly string[] ItemTypes = ["Product", "Service", "Equipment"];

		private async Task<ReportTable> CurrentInventoryAsync(Frame frame, CancellationToken cancellationToken)
		{
			var items = await stock.CurrentAsync(frame.CompanyId, cancellationToken);
			var summary = await stock.SummaryAsync(frame.CompanyId, cancellationToken);
			return new ReportTable
			{
				Columns = [new("name", "Name", "text"), new("partNumber", "Part number", "text"), new("type", "Type", "text"), new("location", "Location", "text"), new("branch", "Branch", "text"),
					new("quantity", "Quantity", "number", true), new("cost", "Cost", "money"), new("value", "Value", "money", true)],
				Lines = items.Select(i => new ReportLine(i.Id.ToString(), $"{StockPage}?item={i.Id}",
					[i.Name, i.PartNumber, ItemTypes[i.TypeId - 1], i.LocationName, i.OrgUnitName, i.Quantity, i.UnitCost, i.Value])).ToList(),
				Figures = [Figure("Items", summary.Items, address: StockPage), Figure("Units", summary.UnitsOnHand, address: StockPage), Figure("Value", summary.InventoryValue, "money", StockPage)],
			};
		}

		private async Task<ReportTable> InventoryReorderAsync(Frame frame, CancellationToken cancellationToken)
		{
			var items = await stock.ReorderAsync(frame.CompanyId, cancellationToken);
			return new ReportTable
			{
				Columns = [new("name", "Name", "text"), new("partNumber", "Part number", "text"), new("vendor", "Vendor", "text"), new("onHand", "On hand", "number", true),
					new("reorderPoint", "Reorder point", "number"), new("onOrder", "On order", "number", true), new("minOrder", "Minimum order", "number"), new("cost", "Cost", "money"), new("reason", "Reason", "text")],
				Lines = items.Select(i => new ReportLine(i.Id.ToString(), $"{StockPage}?item={i.Id}",
					[i.Name, i.PartNumber, i.Vendor, i.OnHand, i.ReorderPoint, i.OnOrder, i.MinOrder, i.UnitCost,
						i.OnBackorder ? "On backorder" : i.OnHand == 0 ? "Out of stock" : "At or below the reorder point"])).ToList(),
				Figures = [Figure("Need attention", items.Count, address: $"{StockPage}?attention=1")],
			};
		}

		private async Task<ReportTable> TimeCardAsync(Frame frame, CancellationToken cancellationToken)
		{
			// Two days around the period: a stretch can start the evening before it or end after its last day.
			var entries = await kiosk.TimeCardEntriesAsync(frame.CompanyId, frame.From.AddDays(-2), frame.To.AddDays(2), cancellationToken);
			var rows = entries.GroupBy(e => e.UserId).SelectMany(person =>
			{
				var latest = person.Last();
				var days = TimeCardRules.Days(person.Select(e => (new ClockEntry(e.ActionId, e.At), e.ActionId != KioskAction.Pto && e.StatusId != KioskStatus.Declined)).ToList(), frame.Zone, frame.Today);
				return days.Where(d => d.Day >= frame.From && d.Day <= frame.To).Select(d => (person.Key, Name: latest.Name ?? $"User {person.Key}", latest.Department, Day: d));
			}).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Key).ThenBy(r => r.Day.Day).ToList();
			static decimal Hours(TimeSpan span) => Math.Round((decimal)span.TotalHours, 2);
			return new ReportTable
			{
				Columns = [new("person", "Person", "text"), new("department", "Department", "text"), new("day", "Day", "date"), new("firstIn", "First in", "time"), new("lastOut", "Last out", "time"),
					new("worked", "Worked (h)", "hours", true), new("break", "Break (h)", "hours", true), new("personal", "Personal (h)", "hours", true), new("entries", "Entries", "number", true),
					new("remark", "Remark", "text")],
				Lines = rows.Select(r => new ReportLine($"{r.Key}-{r.Day.Day:yyyy-MM-dd}", $"/kiosk?tab=records&from={r.Day.Day:yyyy-MM-dd}&to={r.Day.Day:yyyy-MM-dd}",
					[r.Name, r.Department, r.Day.Day, r.Day.FirstIn, r.Day.LastOut, Hours(r.Day.Worked), Hours(r.Day.Break), Hours(r.Day.Personal), r.Day.Entries, r.Day.Remark])).ToList(),
				Notes = [new() { Text = "Time off and declined entries are counted as entries and give no time. A stretch without an end counts nothing." }],
			};
		}
	}
}
