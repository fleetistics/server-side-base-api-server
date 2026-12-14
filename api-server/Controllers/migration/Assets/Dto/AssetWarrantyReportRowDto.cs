namespace api_server.Assets
{
	/// <summary>One row of the Asset Warranty Status report: a warranty of an asset, or "no coverage" for an asset without any (the warranty fields are then absent).</summary>
	public class AssetWarrantyReportRowDto
	{
		public int AssetId { get; set; }
		public string AssetCode { get; set; } = default!;
		public short AssetTypeId { get; set; }
		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public int? OrgUnitId { get; set; }
		public string? OrgUnitName { get; set; }
		/// <summary>The asset's current odometer, metres: the linked device's reading, else the last manual one.</summary>
		public double? OdometerMeters { get; set; }
		/// <summary><see cref="MeterSource"/>: 1 GPS, 2 manual.</summary>
		public short? OdometerSourceId { get; set; }
		/// <summary>GPS: the day of the reading in the company zone. Manual: the meter reading date (absent when none was entered).</summary>
		public DateOnly? OdometerDate { get; set; }
		/// <summary>The asset's current engine time, seconds.</summary>
		public double? EngineSeconds { get; set; }
		public short? EngineSourceId { get; set; }
		public DateOnly? EngineDate { get; set; }
		public int? WarrantyId { get; set; }
		public short? WarrantyTypeId { get; set; }
		public string? Provider { get; set; }
		public string? PolicyNumber { get; set; }
		public DateOnly? StartDate { get; set; }
		public DateOnly? ExpiryDate { get; set; }
		public double? ExpiryMeters { get; set; }
		public double? ExpiryEngineSeconds { get; set; }
		public WarrantyEvaluationDto Evaluation { get; set; } = new();
	}
}
