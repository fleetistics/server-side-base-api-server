using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Kiosk;
using exs.Database.Commons.Interfaces;

namespace api_server.Reports
{
	public enum ReportOutcome { Done, Invalid, ReportNotFound, TooManyRows }

	public sealed record ReportResult<T>(ReportOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null, string? Message = null);

	public interface IReportsService
	{
		/// <summary>One page of 50 rows, or with <paramref name="all"/> every matching row for print, at most 2,000.</summary>
		Task<ReportResult<ReportTableDto>> TableAsync(int companyId, string report, ReportQuery query, bool all, CancellationToken cancellationToken);
		/// <summary>The whole filter as CSV, at most 10,000 rows.</summary>
		Task<ReportResult<byte[]>> ExportAsync(int companyId, string report, ReportQuery query, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The reports of the caller's company. Each one reads through the service or shared query of the page it is based on, so that its figures equal that page's.
	/// Days and months are the company's; a period includes its last day.
	/// </summary>
	public sealed partial class ReportsService(IRepository repository, ICompanySettingsService settings, IWorkOrdersService workOrders, IMaintenanceService maintenance, IStockService stock,
		IKioskRecordsService kiosk, TimeProvider time) : IReportsService
	{
		public const int PageSize = 50;
		private const int PrintMaxRows = 2_000;
		private const int ExportMaxRows = 10_000;
		private const int SearchMax = 100;

		private enum Period { None, Month, Year }

		/// <summary>What a report is built for: the company, its zone and today, and the days of the period.</summary>
		private sealed record Frame(int CompanyId, TimeZoneInfo Zone, DateOnly Today, DateOnly From, DateOnly To)
		{
			public DateTime Start => AuditLogRules.StartOfDayUtc(From, Zone);
			public DateTime Before => AuditLogRules.StartOfDayUtc(To.AddDays(1), Zone);
			public DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone));
		}

		private Dictionary<string, (Period Period, Func<Frame, CancellationToken, Task<ReportTable>> Build)> Reports => new()
		{
			["out-of-service"] = (Period.None, OutOfServiceAsync),
			["maintenance-status"] = (Period.None, MaintenanceStatusAsync),
			["maintenance-expense"] = (Period.Month, MaintenanceExpenseAsync),
			["cost-of-ownership"] = (Period.Year, CostOfOwnershipAsync),
			["ar-aging"] = (Period.None, ReceivableAgingAsync),
			["job-completion"] = (Period.Month, JobCompletionAsync),
			["current-inventory"] = (Period.None, CurrentInventoryAsync),
			["inventory-reorder"] = (Period.None, InventoryReorderAsync),
			["time-card"] = (Period.Month, TimeCardAsync),
		};

		private sealed record Built(Frame Frame, Period Period, ReportTable Table);

		private async Task<ReportResult<Built>> BuildAsync(int companyId, string report, ReportQuery query, CancellationToken cancellationToken)
		{
			if (!Reports.TryGetValue(report, out var definition)) return new(ReportOutcome.ReportNotFound);
			if (query.Search?.Trim().Length > SearchMax) return Invalid<Built>("Search", $"Search for at most {SearchMax} characters.");
			var zone = AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(companyId, cancellationToken));
			var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);

			DateOnly from = today, to = today;
			if (definition.Period != Period.None)
			{
				// Far enough for any record, and no date arithmetic overflows.
				DateOnly first = new(2000, 1, 1), last = new(2100, 12, 31);
				if (query.From is { } f && (f < first || f > last)) return Invalid<Built>("From", "Enter a date from 2000 to 2100.");
				if (query.To is { } t && (t < first || t > last)) return Invalid<Built>("To", "Enter a date from 2000 to 2100.");
				to = query.To ?? today;
				var month = new DateOnly(to.Year, to.Month, 1);
				from = query.From ?? (definition.Period == Period.Year ? month.AddMonths(-11) : month);
				if (from > to) return Invalid<Built>("From", "The first day is after the last.");
				if (to >= from.AddMonths(12)) return Invalid<Built>("To", "Choose at most 12 months.");
			}
			var frame = new Frame(companyId, zone, today, from, to);
			return new(ReportOutcome.Done, new Built(frame, definition.Period, await definition.Build(frame, cancellationToken)));
		}

		private static ReportResult<T> Invalid<T>(string field, string message) => new(ReportOutcome.Invalid, Errors: new() { [field] = [message] });

		public async Task<ReportResult<ReportTableDto>> TableAsync(int companyId, string report, ReportQuery query, bool all, CancellationToken cancellationToken)
		{
			if (query.Page is < 1 or > 10_000) return Invalid<ReportTableDto>("Page", "Page must be between 1 and 10000.");
			var built = await BuildAsync(companyId, report, query, cancellationToken);
			if (built.Outcome != ReportOutcome.Done) return new(built.Outcome, Errors: built.Errors);
			var (frame, period, table) = built.Value!;
			if (!table.Knows(query.Filter)) return Invalid<ReportTableDto>("Filter", "This report has no such filter.");
			var lines = table.Matching(query.Search, query.Sort, query.Descending, query.Filter);
			if (all && lines.Count > PrintMaxRows) return new(ReportOutcome.TooManyRows, Message: $"Print shows at most {PrintMaxRows:N0} rows. Choose a shorter period or a narrower search.");
			var page = all ? lines : lines.Skip((query.Page - 1) * PageSize).Take(PageSize).ToList();
			return new(ReportOutcome.Done, new ReportTableDto
			{
				Columns = table.Columns.Select(c => new ReportColumnDto { Key = c.Key, Title = c.Title, Kind = c.Kind }).ToList(),
				Rows = page.Select(l => new ReportRowDto { Id = l.Id, Address = l.Address, Cells = l.Values.Select(ReportTable.Cell).ToList() }).ToList(),
				Totals = table.Totals(lines), Figures = table.Figures, Months = table.Months, Notes = table.Notes, Total = table.Lines.Count, TotalMatching = lines.Count, PageSize = PageSize,
				From = period == Period.None ? null : frame.From, To = period == Period.None ? null : frame.To, AsOf = time.GetUtcNow().UtcDateTime, TimeZoneId = frame.Zone.Id,
			});
		}

		public async Task<ReportResult<byte[]>> ExportAsync(int companyId, string report, ReportQuery query, CancellationToken cancellationToken)
		{
			var built = await BuildAsync(companyId, report, query, cancellationToken);
			if (built.Outcome != ReportOutcome.Done) return new(built.Outcome, Errors: built.Errors);
			if (!built.Value!.Table.Knows(query.Filter)) return Invalid<byte[]>("Filter", "This report has no such filter.");
			var lines = built.Value.Table.Matching(query.Search, query.Sort, query.Descending, query.Filter);
			if (lines.Count > ExportMaxRows) return new(ReportOutcome.TooManyRows, Message: "Choose a shorter period or a narrower search.");
			return new(ReportOutcome.Done, built.Value.Table.Csv(lines, built.Value.Frame.Zone));
		}

		private static ReportFigureDto Figure(string label, decimal value, string kind = "number", string? address = null) => new() { Label = label, Value = value, Kind = kind, Address = address };

		/// <summary>A figure that counts lines of the table.</summary>
		private static ReportFigureDto Figure(string label, List<ReportLine> lines, string key) =>
			new() { Label = label, Value = ReportTable.Of(lines, key).Count(), Kind = "number", Key = key };
	}
}
