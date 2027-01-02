namespace api_server.Reports
{
	public class TcoQuery
	{
		/// <summary>First and last day of the company's calendar, both included, at most 12 months; without them the last 12.</summary>
		public DateOnly? From { get; set; }
		public DateOnly? To { get; set; }
		/// <summary>Part of the asset's code or name.</summary>
		public string? Search { get; set; }
		/// <summary>The purchase price counts in the month the asset was acquired.</summary>
		public bool IncludePurchase { get; set; } = true;
		/// <summary>Only this unit of the organization and everything below it; without one everything the caller sees.</summary>
		public int? OrgUnitId { get; set; }
		/// <summary>"distance" or "engine": only the assets that have that figure in the period.</summary>
		public string? Figure { get; set; }
	}

	/// <summary>One month, or the total, of a row.</summary>
	public class TcoCellDto
	{
		public decimal Maintenance { get; set; }
		public decimal Fuel { get; set; }
		public decimal Other { get; set; }
		public decimal Purchase { get; set; }
		public decimal Cost { get; set; }
		/// <summary>Null when nothing is known.</summary>
		public double? DistanceMetres { get; set; }
		public double? EngineSeconds { get; set; }
	}

	public class TcoRowDto
	{
		/// <summary>Null for the cost that has no asset.</summary>
		public int? AssetId { get; set; }
		public required string AssetCode { get; set; }
		public string? AssetName { get; set; }
		/// <summary>The first and last cost date on file, in any month.</summary>
		public DateOnly? FirstEntry { get; set; }
		public DateOnly? LastEntry { get; set; }
		public required List<TcoCellDto> Months { get; set; }
		public required TcoCellDto Total { get; set; }
	}

	/// <summary>Over the rows the search matches, whatever the figure filter.</summary>
	public class TcoSummaryDto
	{
		public int Assets { get; set; }
		public decimal Cost { get; set; }
		public double? DistanceMetres { get; set; }
		public double? EngineSeconds { get; set; }
		public int DistanceAssets { get; set; }
		public int EngineAssets { get; set; }
		/// <summary>Over the assets that have both a cost and a distance; null under 1,000 metres.</summary>
		public decimal? CostPerKm { get; set; }
		/// <summary>Over the assets that have both a cost and engine time.</summary>
		public decimal? CostPerEngineHour { get; set; }
		public DateOnly? FirstEntry { get; set; }
		public DateOnly? LastEntry { get; set; }
	}

	public class TcoReportDto
	{
		public DateOnly From { get; set; }
		public DateOnly To { get; set; }
		/// <summary>The first day of each month of the period.</summary>
		public required List<DateOnly> Months { get; set; }
		public required List<TcoRowDto> Rows { get; set; }
		/// <summary>Per month over the rows shown.</summary>
		public required List<TcoCellDto> MonthTotals { get; set; }
		public required TcoCellDto Total { get; set; }
		public required TcoSummaryDto Summary { get; set; }
		public required List<ReportNoteDto> Notes { get; set; }
		public DateTime AsOf { get; set; }
		public required string TimeZoneId { get; set; }
	}
}
