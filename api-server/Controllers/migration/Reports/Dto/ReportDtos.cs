namespace api_server.Reports
{
	public class ReportQuery
	{
		/// <summary>First and last day of the company's calendar, both included; only for reports with a period.</summary>
		public DateOnly? From { get; set; }
		public DateOnly? To { get; set; }
		public string? Search { get; set; }
		/// <summary>A column key; without one the report's own order.</summary>
		public string? Sort { get; set; }
		public bool Descending { get; set; }
		public int Page { get; set; } = 1;
		/// <summary>The key of one of the report's figures: only the lines that figure counts.</summary>
		public string? Filter { get; set; }
	}

	public class ReportColumnDto
	{
		public string Key { get; set; } = default!;
		public string Title { get; set; } = default!;
		/// <summary>text, number, money, hours, date or time.</summary>
		public string Kind { get; set; } = default!;
	}

	/// <summary>One of the four is set; none means there is no value.</summary>
	public class ReportCellDto
	{
		public string? Text { get; set; }
		public decimal? Number { get; set; }
		public DateOnly? Date { get; set; }
		public DateTime? Time { get; set; }
	}

	public class ReportRowDto
	{
		public string Id { get; set; } = default!;
		/// <summary>The portal address the row opens, or null.</summary>
		public string? Address { get; set; }
		public List<ReportCellDto> Cells { get; set; } = [];
	}

	public class ReportFigureDto
	{
		public string Label { get; set; } = default!;
		public decimal Value { get; set; }
		public string Kind { get; set; } = default!;
		public string? Address { get; set; }
		/// <summary>Set when the figure stands for a set of lines; the value of Filter that lists them.</summary>
		public string? Key { get; set; }
	}

	public class ReportNoteDto
	{
		public string Text { get; set; } = default!;
		public string? Address { get; set; }
	}

	public class ReportMonthDto
	{
		/// <summary>The first day of the month.</summary>
		public DateOnly Month { get; set; }
		public decimal Maintenance { get; set; }
		public decimal Fuel { get; set; }
		public decimal Other { get; set; }
		public decimal Total { get; set; }
	}

	public class ReportTableDto
	{
		public List<ReportColumnDto> Columns { get; set; } = [];
		public List<ReportRowDto> Rows { get; set; } = [];
		/// <summary>One cell per column, over every row the search matches.</summary>
		public List<ReportCellDto> Totals { get; set; } = [];
		/// <summary>Over the whole report, the search aside.</summary>
		public List<ReportFigureDto> Figures { get; set; } = [];
		/// <summary>Cost of ownership only.</summary>
		public List<ReportMonthDto> Months { get; set; } = [];
		public List<ReportNoteDto> Notes { get; set; } = [];
		public int Total { get; set; }
		public int TotalMatching { get; set; }
		public int PageSize { get; set; }
		/// <summary>Null for a report without a period.</summary>
		public DateOnly? From { get; set; }
		public DateOnly? To { get; set; }
		public DateTime AsOf { get; set; }
		public string TimeZoneId { get; set; } = default!;
	}
}
