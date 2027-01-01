using System.Globalization;
using System.Text;
using api_server.Inventory;

namespace api_server.Reports
{
	public sealed record ReportColumn(string Key, string Title, string Kind, bool Sum = false);

	/// <summary>A value is a string, a number, a DateOnly, a UTC DateTime or null.</summary>
	public sealed record ReportLine(string Id, string? Address, object?[] Values)
	{
		/// <summary>The figures that count this line.</summary>
		public string[] Keys { get; init; } = [];
	}

	/// <summary>A whole report before search, sort and paging. One form for all of them, so those exist once.</summary>
	public sealed class ReportTable
	{
		public required List<ReportColumn> Columns { get; init; }
		public required List<ReportLine> Lines { get; init; }
		public List<ReportFigureDto> Figures { get; init; } = [];
		public List<ReportNoteDto> Notes { get; init; } = [];
		/// <summary>The summary by group over the lines that match; only the maintenance expense report has one.</summary>
		public Func<List<ReportColumn>, List<ReportLine>, List<ReportGroupDto>>? ByAsset { get; init; }

		/// <summary>The key of a figure that counts every line.</summary>
		public const string AllLines = "all";

		/// <summary>The lines a figure counts; the figure's value and the filtered list both come from here.</summary>
		public static IEnumerable<ReportLine> Of(IEnumerable<ReportLine> lines, string? key) =>
			key is null or AllLines ? lines : lines.Where(l => l.Keys.Contains(key));

		public bool Knows(string? key) => key == null || Figures.Any(f => f.Key == key);

		/// <summary>The lines of the asked figure that hold the term in a text value, in the asked order.</summary>
		public List<ReportLine> Matching(string? search, string? sort, bool descending, string? key = null)
		{
			var lines = Of(Lines, key);
			var term = search?.Trim();
			if (!string.IsNullOrEmpty(term)) lines = lines.Where(l => l.Values.Any(v => v is string s && s.Contains(term, StringComparison.OrdinalIgnoreCase)));
			var at = Columns.FindIndex(c => string.Equals(c.Key, sort, StringComparison.OrdinalIgnoreCase));
			if (at >= 0)
			{
				// Empty values are last in both directions; the report's own order breaks ties.
				var ordered = lines.OrderBy(l => l.Values[at] == null);
				var comparer = Comparer<object?>.Create(Compare);
				lines = descending ? ordered.ThenByDescending(l => l.Values[at], comparer) : ordered.ThenBy(l => l.Values[at], comparer);
			}
			return lines.ToList();
		}

		private static int Compare(object? a, object? b) => (a, b) switch
		{
			(null, _) or (_, null) => 0,
			(string x, string y) => StringComparer.OrdinalIgnoreCase.Compare(x, y),
			(DateOnly x, DateOnly y) => x.CompareTo(y),
			(DateTime x, DateTime y) => x.CompareTo(y),
			(DateOnly x, DateTime y) => x.CompareTo(DateOnly.FromDateTime(y)),
			(DateTime x, DateOnly y) => DateOnly.FromDateTime(x).CompareTo(y),
			_ => Convert.ToDecimal(a, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(b, CultureInfo.InvariantCulture)),
		};

		public static ReportCellDto Cell(object? value) => value switch
		{
			null => new(),
			string s => new() { Text = s },
			DateOnly d => new() { Date = d },
			DateTime t => new() { Time = DateTime.SpecifyKind(t, DateTimeKind.Utc) },
			_ => new() { Number = Convert.ToDecimal(value, CultureInfo.InvariantCulture) },
		};

		public List<ReportCellDto> Totals(List<ReportLine> lines) =>
			Columns.Select((c, i) => c.Sum ? Cell(lines.Sum(l => l.Values[i] == null ? 0m : Convert.ToDecimal(l.Values[i], CultureInfo.InvariantCulture))) : Cell(i == 0 ? "Total" : null)).ToList();

		/// <summary>Times are written in the company's zone. With the byte order mark, so that a spreadsheet reads it as UTF-8.</summary>
		public byte[] Csv(List<ReportLine> lines, TimeZoneInfo zone)
		{
			var csv = new StringBuilder().AppendJoin(',', Columns.Select(c => StockService.CsvField(c.Title))).Append("\r\n");
			foreach (var line in lines)
			{
				csv.AppendJoin(',', line.Values.Select((v, i) => v switch
				{
					null => "",
					string s => StockService.CsvField(s),
					DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
					DateTime t => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t, DateTimeKind.Utc), zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
					// A number is not a formula: a negative one keeps its minus sign without the apostrophe.
					_ => Convert.ToDecimal(v, CultureInfo.InvariantCulture).ToString(Columns[i].Kind is "money" or "hours" ? "0.00" : "0.##", CultureInfo.InvariantCulture),
				})).Append("\r\n");
			}
			return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
		}
	}
}
