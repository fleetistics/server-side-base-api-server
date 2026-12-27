namespace api_server.FleetManagement
{
	public class MaintenanceDashboardDto
	{
		/// <summary>Pending services due this week and overdue.</summary>
		public int DueThisWeek { get; set; }
		public int Overdue { get; set; }
		/// <summary>Assets with an open out of service period.</summary>
		public int AssetsOutOfService { get; set; }
		/// <summary>Open orders whose due date is today or past.</summary>
		public int SlaRisk { get; set; }
	}

	/// <summary>An asset that is not Sold.</summary>
	public class MaintenanceAssetDto
	{
		public int Id { get; set; }
		public required string AssetCode { get; set; }
		public short AssetTypeId { get; set; }
		public string? Vin { get; set; }
		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public short StatusId { get; set; }
		/// <summary>The device's reading, else the manual one.</summary>
		public double? OdometerMeters { get; set; }
		public double? EngineSeconds { get; set; }
	}

	public class MaintenanceAssetsDto
	{
		public required List<MaintenanceAssetDto> Items { get; set; }
	}

	/// <summary>The figures of one period of 30 days. A figure is absent without enough data.</summary>
	public class MaintenanceFiguresDto
	{
		/// <summary>Average time from creation to completion of Corrective Repair and Emergency orders.</summary>
		public double? MttrHours { get; set; }
		public int MttrOrders { get; set; }
		/// <summary>Average time between the creation of such an order and the next on the same asset.</summary>
		public double? MtbfHours { get; set; }
		public int MtbfIntervals { get; set; }
		public double? DowntimeHours { get; set; }
		public int DowntimeAssets { get; set; }
		/// <summary>Actual parts and labor of completed orders per kilometre, over the assets whose distance is known.</summary>
		public double? CostPerKm { get; set; }
		public decimal Cost { get; set; }
		public double DistanceMeters { get; set; }
		public int CostAssets { get; set; }
		/// <summary>Assets left out of the cost per distance because their distance is not known.</summary>
		public int CostAssetsLeftOut { get; set; }
	}

	public class MaintenanceMonthDto
	{
		/// <summary>The first day of the month, in the company's time zone.</summary>
		public DateOnly Month { get; set; }
		public double? MttrHours { get; set; }
		public int Orders { get; set; }
		/// <summary>The current month, not over yet.</summary>
		public bool SoFar { get; set; }
	}

	public class MaintenanceReportDto
	{
		public required MaintenanceFiguresDto Current { get; set; }
		public required MaintenanceFiguresDto Previous { get; set; }
		/// <summary>Twelve months, oldest first.</summary>
		public required List<MaintenanceMonthDto> Trend { get; set; }
	}
}
