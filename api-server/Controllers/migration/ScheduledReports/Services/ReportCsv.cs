using System.Globalization;
using System.Text;
using api_server.CompanySettings;
using api_server.FleetManagement;
using db_model.FleetManagement;
using db_model.ScheduledReports;

namespace api_server.ScheduledReports
{
	public sealed record ReportFile(byte[] Content, int Rows);

	/// <summary>
	/// The CSV of a report: what the page's own Export gives with no filter set, made on the server. The rows come from the page's service; the columns, names and
	/// texts are those of the portal (WorkOrdersPage, PendingTab, ExpensesPage, fuel-card-model and export-csv), so a change there belongs here too. Units are the
	/// company's, because a run has no user. The rows are those of the level of the schedule's responsible person.
	/// </summary>
	public interface IReportCsvService
	{
		/// <summary>From and To are used only by a report with a period.</summary>
		Task<ReportFile> BuildAsync(int companyId, int userId, short reportId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
	}

	public sealed class ReportCsvService(IWorkOrdersService workOrders, IServiceSchedulesService schedules, IExpensesService expenses,
		IFuelTransactionsService fuel, ICompanySettingsService settings) : IReportCsvService
	{
		private const double MetresPerMile = 1609.344;
		private const double LitresPerGallon = 3.785411784;
		private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

		private static readonly string[] OrderStatuses = ["Draft", "Approved", "In Progress", "On Hold", "Completed", "Archived"];
		private static readonly string[] Priorities = ["Low", "Medium", "High", "Critical"];
		private static readonly string[] Sources =
			["Operator Complaint", "Driver Inspection", "Preventive Maintenance", "Predictive Alert", "DTC / Diagnostic", "Telematics", "Walk-around", "Scheduled Job", "Other", "CSV import"];
		private static readonly string[] ExpenseKinds = ["Work related", "Personal"];
		private static readonly string[] ExpenseStatuses = ["Awaiting approval", "Approved", "Rejected"];
		private static readonly string[] Dispositions = ["Pending", "Approved", "Flagged", "Fraud"];

		public async Task<ReportFile> BuildAsync(int companyId, int userId, short reportId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) => reportId switch
		{
			ScheduledReportKind.MaintenanceOrders => await OrdersAsync(companyId, userId, cancellationToken),
			ScheduledReportKind.ServiceSchedules => await PendingAsync(companyId, userId, cancellationToken),
			ScheduledReportKind.Expenses => await ExpensesAsync(companyId, userId, from, to, cancellationToken),
			ScheduledReportKind.FuelTransactions => await FuelAsync(companyId, userId, from, to, cancellationToken),
			_ => throw new ArgumentOutOfRangeException(nameof(reportId)),
		};

		private async Task<ReportFile> OrdersAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var export = await workOrders.ExportAsync(companyId, userId, new WorkOrderQuery(null, null, "number", true, null), cancellationToken);
			return Csv(["Maintenance Order", "Asset", "Title", "Priority", "Assigned", "Source", "Due", "Status"], export.Items.Select(o => new[]
			{
				$"WO-{o.Number}", o.AssetCode, o.Title, Name(Priorities, o.PriorityId), o.AssigneeName ?? "Unassigned", Name(Sources, o.SourceId),
				Day(o.DueDate), Name(OrderStatuses, o.StatusId),
			}));
		}

		private async Task<ReportFile> PendingAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var metric = await MetricAsync(companyId, cancellationToken);
			var export = await schedules.ExportAsync(companyId, userId, new ServiceScheduleQuery("pending", null, null, "due", false), cancellationToken);
			return Csv(["ID", "Asset", "Task", "Trigger", "Due", "Priority", "Maintenance Order"], export.Items.Select(r => new[]
			{
				$"S-{r.Number}", r.AssetCode, r.Task, r.Trigger == 1 ? "Recurring" : "Meter", DueText(r, metric), Name(Priorities, r.PriorityId),
				r.OpenOrderNumber is { } number and not 0 ? $"WO-{number}" : "",
			}));
		}

		private async Task<ReportFile> ExpensesAsync(int companyId, int userId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
		{
			var export = await expenses.ExportAsync(companyId, userId, new ExpenseQuery(null, null, null, null, from, to, "date", true), cancellationToken);
			return Csv(["Number", "Date", "Item", "Vendor", "Category", "Assets", "Job", "By", "Amount", "Tip", "Tax", "Total", "Reimbursable", "Kind", "Status", "Reason"],
				export.Items.Select(r => new[]
				{
					$"EXP-{r.Number}", Day(r.ExpenseDate), r.Item, r.Vendor ?? "", Name(ExpenseCategory.Names, r.CategoryId, "Other"), string.Join(' ', r.AssetCodes), r.Job ?? "",
					r.CreatedByName ?? "", Money(r.Amount), Money(r.Tip), Money(r.Tax), Money(r.Total), r.IsReimbursable ? "Yes" : "No", Name(ExpenseKinds, r.KindId),
					Name(ExpenseStatuses, r.StatusId), r.Reason ?? "",
				}));
		}

		private async Task<ReportFile> FuelAsync(int companyId, int userId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
		{
			var metric = await MetricAsync(companyId, cancellationToken);
			var unit = metric ? "L" : "gal";
			var perUnit = metric ? 1 : 1 / LitresPerGallon;
			string Volume(double? litres) => litres is { } value ? (metric ? value : value / LitresPerGallon).ToString("F3", Invariant) : "";
			var export = await fuel.ExportAsync(companyId, userId, new FuelTransactionQuery(from, to, null, null, "date", true), cancellationToken);
			return Csv(["Number", "Disposition", "Date", "Time", "Driver", "Card", "Asset", "Station", $"Fuel volume ({unit})", $"Price per {unit}", "Fuel amount",
				$"DEF volume ({unit})", "DEF amount", "Non-fuel amount", "Start %", "End %", $"Over Cap ({unit})"], export.Items.Select(r => new[]
			{
				$"F-{r.Number}", Name(Dispositions, r.DispositionId, "—"), Day(r.Date), r.Time.ToString("HH:mm", Invariant), r.DriverName ?? "", $"****{r.CardLast4}",
				r.AssetCode ?? r.AssetText ?? "", r.Station ?? "", Volume((double?)r.FuelLitres),
				r.PricePerLitre is { } price ? ((double)price / perUnit).ToString("F4", Invariant) : "", Money(r.FuelAmount), Volume((double?)r.DefLitres),
				Money(r.DefAmount), Money(r.NonFuelAmount), Plain(r.StartPercent), Plain(r.EndPercent), Volume(r.OverCapLitres),
			}));
		}

		// As dueText of the portal.
		private static string DueText(ServiceScheduleRowDto row, bool metric)
		{
			if (row.State == 4) return "No reading";
			if (row.DaysLeft is { } days)
			{
				return days switch
				{
					0 => "Today",
					1 => "Tomorrow",
					> 0 => $"In {days.ToString("N0", Invariant)} days",
					_ => $"{(-days).ToString("N0", Invariant)} {(days == -1 ? "day" : "days")} over",
				};
			}
			if (row.RemainingMeters is { } metres)
			{
				var inUnit = metric ? Round(metres / 1000, 1000) : Round(metres / MetresPerMile, 100);
				return MeterText(metres, inUnit, metric ? "km" : "mi");
			}
			var seconds = row.RemainingEngineSeconds ?? 0;
			return MeterText(seconds, seconds / 3600, "hr");
		}

		private static string MeterText(double remaining, double inUnit, string unit)
		{
			if (remaining == 0) return "Due now";
			var whole = Math.Floor(Math.Abs(inUnit) + 0.5);
			var amount = whole == 0 ? $"less than 1 {unit}" : $"{whole.ToString("N0", Invariant)} {unit}";
			return $"{amount} {(remaining < 0 ? "over" : "left")}";
		}

		/// <summary>Math.round of the portal: halves go up.</summary>
		private static double Round(double value, double factor) => Math.Floor(value * factor + 0.5) / factor;

		private async Task<bool> MetricAsync(int companyId, CancellationToken cancellationToken)
		{
			var value = (await settings.GetAsync(companyId, cancellationToken)).FirstOrDefault(s => s.Name == CompanySettingNames.Units)?.Value;
			// The stored value is a JSON string; Standard when it is not set.
			return value?.Trim().Trim('"') == "Metric";
		}

		private static string Name(IReadOnlyList<string> names, int? id, string missing = "") => id >= 1 && id <= names.Count ? names[id.Value - 1] : missing;
		private static string Day(DateOnly? date) => date?.ToString("yyyy-MM-dd", Invariant) ?? "";
		private static string Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.00", Invariant);
		/// <summary>A number as JavaScript writes it: without trailing zeros.</summary>
		private static string Plain(decimal? value) => value is { } v ? ((double)v).ToString(Invariant) : "";

		// As export-csv.ts: RFC 4180, CRLF, UTF-8 with byte-order mark, and no cell that a spreadsheet would run as a formula.
		private static ReportFile Csv(string[] headers, IEnumerable<string[]> rows)
		{
			var text = new StringBuilder();
			Append(headers);
			var count = 0;
			foreach (var row in rows)
			{
				Append(row);
				count++;
			}
			var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
			return new ReportFile([.. encoding.GetPreamble(), .. encoding.GetBytes(text.ToString())], count);

			void Append(string[] cells)
			{
				for (var i = 0; i < cells.Length; i++)
				{
					if (i > 0) text.Append(',');
					var safe = cells[i].Length > 0 && cells[i][0] is '=' or '+' or '-' or '@' ? "'" + cells[i] : cells[i];
					if (safe.AsSpan().IndexOfAny(",\"\r\n") >= 0) text.Append('"').Append(safe.Replace("\"", "\"\"")).Append('"');
					else text.Append(safe);
				}
				text.Append("\r\n");
			}
		}
	}
}
