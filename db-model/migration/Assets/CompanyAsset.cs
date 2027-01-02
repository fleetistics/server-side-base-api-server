namespace db_model.Assets
{
	/// <summary>
	/// One asset (vehicle, trailer, equipment ...) in a company's registry. Assets are never deleted: one that leaves the company gets the status Sold.
	/// Measures are stored in base metric units (metres, seconds, litres, kg, mm, kPa, kWh) and converted by the client to the user's unit system.
	/// All FKs are Restrict: the row carries history, and companies, users and devices are soft-deleted.
	/// </summary>
	public class CompanyAsset
	{
		public int Id { get; set; }

		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }

		/// <summary>The design's "Asset ID". Trimmed, case as typed; unique per company, case-insensitively (collation).</summary>
		public string AssetCode { get; set; } = default!;

		public short AssetTypeId { get; set; }
		/// <summary>No database default: the service always sets it (Active when not sent).</summary>
		public short StatusId { get; set; }
		/// <summary>No database default: the service always sets it (Owned when not sent).</summary>
		public short OwnershipId { get; set; }

		/// <summary>A Branch-level unit of the same company; null = no branch. An inactive unit may stay on an asset but cannot be newly set.</summary>
		public int? OrgUnitId { get; set; }

		/// <summary>The GPS device of the same company this asset is on. At most one asset per device (filtered unique index).</summary>
		public int? GpsDeviceId { get; set; }

		/// <summary>The primary driver, an active member when set. A user who later leaves stays here and is shown as "Not active".</summary>
		public int? DriverUserId { get; set; }

		public DateOnly? AcquisitionDate { get; set; }
		/// <summary>numeric(12,2), no currency.</summary>
		public decimal? AcquisitionCost { get; set; }
		public DateOnly? InServiceDate { get; set; }

		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public string? Trim { get; set; }
		public string? BodyType { get; set; }
		public string? Color { get; set; }
		/// <summary>"VIN / Serial": trimmed, upper-case, at most 17.</summary>
		public string? Vin { get; set; }
		/// <summary>US weight class 1-8 (GVWR).</summary>
		public short? VehicleClass { get; set; }
		/// <summary>Upper-case.</summary>
		public string? Plate { get; set; }
		/// <summary>Two letters, upper-case.</summary>
		public string? PlateState { get; set; }
		public DateOnly? RegistrationExpires { get; set; }
		/// <summary>Free text (Q4).</summary>
		public string? Vendor { get; set; }
		/// <summary>numeric(12,2), no currency.</summary>
		public decimal? PurchasePrice { get; set; }
		/// <summary>numeric(12,2), no currency. A stored fact only: no report or cost figure uses it.</summary>
		public decimal? MonthlyPayment { get; set; }
		/// <summary>The monthly rental or lease payment; as <see cref="MonthlyPayment"/>.</summary>
		public decimal? MonthlyLeasePayment { get; set; }
		/// <summary><see cref="AssetState"/>; null = not set.</summary>
		public short? StateId { get; set; }
		/// <summary>The stored name of the asset's one photo, in the store of the incident files; null = none.</summary>
		public string? PhotoFileName { get; set; }

		public string? EngineMake { get; set; }
		public string? EngineModel { get; set; }
		public string? EngineSerial { get; set; }
		public double? DisplacementLitres { get; set; }
		public short? Cylinders { get; set; }
		/// <summary>Horsepower, in hp for both unit systems.</summary>
		public int? Horsepower { get; set; }
		public string? Transmission { get; set; }
		public string? Drivetrain { get; set; }
		public string? FuelType { get; set; }
		/// <summary>Odometer when the asset was added, metres.</summary>
		public double? StartingMeters { get; set; }
		/// <summary>Engine hours when the asset was added, seconds.</summary>
		public double? StartingEngineSeconds { get; set; }

		public double? FuelCapacityLitres { get; set; }
		public double? DefCapacityLitres { get; set; }
		/// <summary>Battery pack, kWh.</summary>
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

		public string? TireFront { get; set; }
		public string? TireRear { get; set; }
		/// <summary>Inches in both unit systems: the tire industry's unit everywhere (an exception to "length in mm").</summary>
		public double? WheelSizeInches { get; set; }
		public double? TirePressureFrontKpa { get; set; }
		public double? TirePressureRearKpa { get; set; }
		public string? Spare { get; set; }
		public string? TrackSize { get; set; }
		public string? TireManufacturer { get; set; }
		public string? TireMake { get; set; }
		public string? TireModel { get; set; }
		public double? TireStartMeters { get; set; }
		public double? TireEndMeters { get; set; }
		public double? TireStartEngineSeconds { get; set; }
		public double? TireEndEngineSeconds { get; set; }

		/// <summary>The last manual odometer reading, metres (dated by <see cref="MeterReadingDate"/>).</summary>
		public double? ManualOdometerMeters { get; set; }
		/// <summary>The last manual engine-hours reading, seconds.</summary>
		public double? ManualEngineSeconds { get; set; }
		/// <summary>The date of the manual readings (one date for both).</summary>
		public DateOnly? MeterReadingDate { get; set; }
		public double? LastServiceOdometerMeters { get; set; }
		/// <summary><see cref="AssetMeterKind"/>; null = not set.</summary>
		public short? PrimaryMeterKindId { get; set; }
		/// <summary><see cref="AssetTurnoverKind"/>; null = no threshold.</summary>
		public short? TurnoverKindId { get; set; }
		public double? TurnoverMeters { get; set; }
		public DateOnly? TurnoverDate { get; set; }
		public double? TurnoverEngineSeconds { get; set; }
		public int? TurnoverNotifyDays { get; set; }

		public string? Notes { get; set; }

		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }

		public DateTime LatestUpdate { get; set; }

		/// <summary>Loaded only by the service that replaces the list (an Include); the asset's accessory names.</summary>
		public ICollection<CompanyAssetAccessory> Accessories { get; set; } = new List<CompanyAssetAccessory>();

		/// <summary>The asset's warranties. Loaded only by the service that applies a full list (a separate query, not an Include).</summary>
		public ICollection<AssetWarranty> Warranties { get; set; } = new List<AssetWarranty>();
	}
}
