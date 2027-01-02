namespace api_server.Assets
{
	/// <summary>One row of the asset list (Fleet ▸ Administration ▸ Inventory): what the table, the cards, the filters and the export need.</summary>
	public class AssetListDto
	{
		public int Id { get; set; }
		public string AssetCode { get; set; } = default!;
		public short AssetTypeId { get; set; }
		public short StatusId { get; set; }
		public short OwnershipId { get; set; }
		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public string? BodyType { get; set; }
		/// <summary>VIN / serial.</summary>
		public string? Vin { get; set; }
		/// <summary>No currency.</summary>
		public decimal? AcquisitionCost { get; set; }
		public decimal? MonthlyPayment { get; set; }
		public decimal? MonthlyLeasePayment { get; set; }
		/// <summary>1 Operational, 2 Out of Service, 3 End of Life; absent when not set.</summary>
		public short? StateId { get; set; }
		/// <summary>Changes with each new photo; absent when the asset has none.</summary>
		public string? PhotoKey { get; set; }
		public int? OrgUnitId { get; set; }
		public string? OrgUnitName { get; set; }
		/// <summary>The fleet group the asset is in; an asset is in at most one.</summary>
		public int? FleetGroupId { get; set; }
		public string? FleetGroupName { get; set; }
		public int? GpsDeviceId { get; set; }
		/// <summary>The device's name, or its serial when it has none; null when the asset has no device (or it is no longer one of the caller's company).</summary>
		public string? GpsDeviceName { get; set; }
		public string? GpsDeviceSerial { get; set; }
		public int? DriverUserId { get; set; }
		public string? DriverName { get; set; }
		/// <summary>False when there is no driver, or the driver is no longer an active member of the company.</summary>
		public bool DriverIsActive { get; set; }
		/// <summary>How many warranties the asset has.</summary>
		public int WarrantyCount { get; set; }
		/// <summary>The worst-first summary: <see cref="WarrantyStatus.ExpiringSoon"/>, <see cref="WarrantyStatus.Active"/> (a warranty with no limit counts as covered) or <see cref="WarrantyStatus.Expired"/> (all expired). Absent when the asset has no warranty.</summary>
		public short? WarrantyStatusId { get; set; }
		/// <summary>The branch the asset is lent to while it has an active loan (step 7); absent otherwise. The asset stays on its home branch (<see cref="OrgUnitId"/>) during a loan.</summary>
		public string? OnLoanToName { get; set; }
		/// <summary>The return-by date of the active loan, yyyy-MM-dd; absent when the asset is not on loan.</summary>
		public DateOnly? OnLoanUntil { get; set; }
	}
}
