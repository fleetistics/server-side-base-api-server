namespace api_server.Assets
{
	/// <summary>
	/// The full record of an asset. Measures are in base units (metres, seconds, litres, kg, mm, kPa, kWh; the wheel size in inches); null fields are omitted.
	/// </summary>
	public class AssetDto
	{
		public int Id { get; set; }
		public string AssetCode { get; set; } = default!;
		/// <summary><see cref="db_model.Assets.AssetType"/> id.</summary>
		public short AssetTypeId { get; set; }
		/// <summary><see cref="db_model.Assets.AssetStatus"/> id.</summary>
		public short StatusId { get; set; }
		/// <summary><see cref="db_model.Assets.AssetOwnership"/> id.</summary>
		public short OwnershipId { get; set; }
		public int? OrgUnitId { get; set; }
		/// <summary>The branch's name; present while the unit exists (also when it is inactive).</summary>
		public string? OrgUnitName { get; set; }
		/// <summary>The fleet group the asset is in; an asset is in at most one.</summary>
		public int? FleetGroupId { get; set; }
		public string? FleetGroupName { get; set; }
		public int? GpsDeviceId { get; set; }
		/// <summary>The device's name, or its serial when it has none. Null when the device is no longer a device of the caller's company.</summary>
		public string? GpsDeviceName { get; set; }
		public string? GpsDeviceSerial { get; set; }
		public int? DriverUserId { get; set; }
		public string? DriverName { get; set; }
		/// <summary>False when there is no driver, or the driver is no longer an active member of the company ("Not active").</summary>
		public bool DriverIsActive { get; set; }
		public decimal? AcquisitionCost { get; set; }
		public decimal? PurchasePrice { get; set; }
		public decimal? MonthlyPayment { get; set; }
		public decimal? MonthlyLeasePayment { get; set; }
		/// <summary>1 Operational, 2 Out of Service, 3 End of Life; absent when not set.</summary>
		public short? StateId { get; set; }
		/// <summary>Changes with each new photo; absent when the asset has none. The photo itself is read from /api/assets/{id}/photo.</summary>
		public string? PhotoKey { get; set; }
		public DateOnly? AcquisitionDate { get; set; }
		public DateOnly? InServiceDate { get; set; }
		public DateOnly? RegistrationExpires { get; set; }
		public DateOnly? MeterReadingDate { get; set; }
		public DateOnly? TurnoverDate { get; set; }
		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public string? Trim { get; set; }
		public string? BodyType { get; set; }
		public string? Color { get; set; }
		public string? Vendor { get; set; }
		public string? EngineMake { get; set; }
		public string? EngineModel { get; set; }
		public string? EngineSerial { get; set; }
		public string? Transmission { get; set; }
		public string? Drivetrain { get; set; }
		public string? FuelType { get; set; }
		public string? TireFront { get; set; }
		public string? TireRear { get; set; }
		public string? Spare { get; set; }
		public string? TrackSize { get; set; }
		public string? TireManufacturer { get; set; }
		public string? TireMake { get; set; }
		public string? TireModel { get; set; }
		public string? Notes { get; set; }
		public string? Vin { get; set; }
		public string? Plate { get; set; }
		public string? PlateState { get; set; }
		public short? VehicleClass { get; set; }
		public short? Cylinders { get; set; }
		public int? Horsepower { get; set; }
		public int? TurnoverNotifyDays { get; set; }
		public double? DisplacementLitres { get; set; }
		public double? StartingMeters { get; set; }
		public double? StartingEngineSeconds { get; set; }
		public double? FuelCapacityLitres { get; set; }
		public double? DefCapacityLitres { get; set; }
		public double? BatteryKwh { get; set; }
		public double? CurbWeightKg { get; set; }
		public double? GvwrKg { get; set; }
		public double? PayloadKg { get; set; }
		public double? TowingCapacityKg { get; set; }
		public double? WheelbaseMm { get; set; }
		public double? CargoVolumeLitres { get; set; }
		public double? LengthMm { get; set; }
		public double? WidthMm { get; set; }
		public double? HeightMm { get; set; }
		public double? WheelSizeInches { get; set; }
		public double? TirePressureFrontKpa { get; set; }
		public double? TirePressureRearKpa { get; set; }
		public double? TireStartMeters { get; set; }
		public double? TireEndMeters { get; set; }
		public double? TireStartEngineSeconds { get; set; }
		public double? TireEndEngineSeconds { get; set; }
		public double? ManualOdometerMeters { get; set; }
		public double? ManualEngineSeconds { get; set; }
		public double? LastServiceOdometerMeters { get; set; }
		public double? TurnoverMeters { get; set; }
		public double? TurnoverEngineSeconds { get; set; }
		public short? PrimaryMeterKindId { get; set; }
		public short? TurnoverKindId { get; set; }
		/// <summary>Accessory names, in the order they were added.</summary>
		public List<string> Accessories { get; set; } = new();
		/// <summary>The asset's warranties, oldest first (Id ascending), each evaluated with the asset's current meters and the company's today.</summary>
		public List<AssetWarrantyDto> Warranties { get; set; } = new();
		/// <summary>UTC unix time the asset was added.</summary>
		public DateTime CreationDate { get; set; }
	}
}
