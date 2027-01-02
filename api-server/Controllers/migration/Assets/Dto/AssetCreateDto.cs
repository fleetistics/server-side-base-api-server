using System.ComponentModel.DataAnnotations;
using api_server.core;
using db_model.Assets;
using exs.commons.Json;

namespace api_server.Assets
{
	/// <summary>
	/// Creates an asset. Asset ID and type are required; everything else is optional (null = not set). Status defaults to Active and ownership to Owned.
	/// Measures are in base units: metres, seconds, litres, kg, mm, kPa, kWh (the wheel size in inches). Text is trimmed; VIN, plate and plate state are upper-cased.
	/// </summary>
	public class AssetCreateDto : IValidatableObject
	{
		[Required, MaxLength(CompanyAssetLimits.AssetCode * 3)]
		public required string AssetCode { get; set; }

		[Range(AssetType.MinId, AssetType.MaxId)]
		public short AssetTypeId { get; set; }

		[Range(AssetStatus.MinId, AssetStatus.MaxId)]
		public short StatusId { get; set; } = AssetStatus.Active;

		[Range(AssetOwnership.MinId, AssetOwnership.MaxId)]
		public short OwnershipId { get; set; } = AssetOwnership.Owned;

		/// <summary>A Branch-level unit of the company (active).</summary>
		public int? OrgUnitId { get; set; }

		/// <summary>A GPS device of the company that no other asset holds.</summary>
		public int? GpsDeviceId { get; set; }

		/// <summary>An active member of the company.</summary>
		public int? DriverUserId { get; set; }

		/// <summary>A fleet group of the company; the asset is put in it.</summary>
		public int? FleetGroupId { get; set; }

		public decimal? AcquisitionCost { get; set; }

		public decimal? PurchasePrice { get; set; }

		public decimal? MonthlyPayment { get; set; }

		public decimal? MonthlyLeasePayment { get; set; }

		/// <summary>1 Operational, 2 Out of Service, 3 End of Life.</summary>
		public short? StateId { get; set; }

		public DateOnly? AcquisitionDate { get; set; }

		public DateOnly? InServiceDate { get; set; }

		public DateOnly? RegistrationExpires { get; set; }

		public DateOnly? MeterReadingDate { get; set; }

		public DateOnly? TurnoverDate { get; set; }

		public short? Year { get; set; }

		[MaxLength(CompanyAssetLimits.Make * 3)]
		public string? Make { get; set; }

		[MaxLength(CompanyAssetLimits.Model * 3)]
		public string? Model { get; set; }

		[MaxLength(CompanyAssetLimits.Trim * 3)]
		public string? Trim { get; set; }

		[MaxLength(CompanyAssetLimits.BodyType * 3)]
		public string? BodyType { get; set; }

		[MaxLength(CompanyAssetLimits.Color * 3)]
		public string? Color { get; set; }

		[MaxLength(CompanyAssetLimits.Vendor * 3)]
		public string? Vendor { get; set; }

		[MaxLength(CompanyAssetLimits.EngineMake * 3)]
		public string? EngineMake { get; set; }

		[MaxLength(CompanyAssetLimits.EngineModel * 3)]
		public string? EngineModel { get; set; }

		[MaxLength(CompanyAssetLimits.EngineSerial * 3)]
		public string? EngineSerial { get; set; }

		[MaxLength(CompanyAssetLimits.Transmission * 3)]
		public string? Transmission { get; set; }

		[MaxLength(CompanyAssetLimits.Drivetrain * 3)]
		public string? Drivetrain { get; set; }

		[MaxLength(CompanyAssetLimits.FuelType * 3)]
		public string? FuelType { get; set; }

		[MaxLength(CompanyAssetLimits.TireFront * 3)]
		public string? TireFront { get; set; }

		[MaxLength(CompanyAssetLimits.TireRear * 3)]
		public string? TireRear { get; set; }

		[MaxLength(CompanyAssetLimits.Spare * 3)]
		public string? Spare { get; set; }

		[MaxLength(CompanyAssetLimits.TrackSize * 3)]
		public string? TrackSize { get; set; }

		[MaxLength(CompanyAssetLimits.TireManufacturer * 3)]
		public string? TireManufacturer { get; set; }

		[MaxLength(CompanyAssetLimits.TireMake * 3)]
		public string? TireMake { get; set; }

		[MaxLength(CompanyAssetLimits.TireModel * 3)]
		public string? TireModel { get; set; }

		[MaxLength(CompanyAssetLimits.Notes * 3)]
		public string? Notes { get; set; }

		[MaxLength(CompanyAssetLimits.Vin * 3)]
		public string? Vin { get; set; }

		[MaxLength(CompanyAssetLimits.Plate * 3)]
		public string? Plate { get; set; }

		[MaxLength(CompanyAssetLimits.PlateState * 3)]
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

		[Range(AssetMeterKind.MinId, AssetMeterKind.MaxId)]
		public short? PrimaryMeterKindId { get; set; }

		[Range(AssetTurnoverKind.MinId, AssetTurnoverKind.MaxId)]
		public short? TurnoverKindId { get; set; }

		/// <summary>Accessory names on this asset (free names; the catalog is only the form's choices).</summary>
		[MaxLength(CompanyAssetLimits.MaxAccessoriesPerAsset)]
		public List<string>? Accessories { get; set; }

		/// <summary>The asset's warranties, saved with it. A warranty id here answers 400 WarrantyNotFound (a new asset has none). At most 20.</summary>
		public List<AssetWarrantyInputDto>? Warranties { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			var r = new List<ValidationResult>();
			AssetRules.Code(r, AssetCode);
			AssetRules.IntRange(r, "OrgUnitId", OrgUnitId, 1, int.MaxValue);
			AssetRules.IntRange(r, "GpsDeviceId", GpsDeviceId, 1, int.MaxValue);
			AssetRules.IntRange(r, "DriverUserId", DriverUserId, 1, int.MaxValue);
			AssetRules.IntRange(r, "FleetGroupId", FleetGroupId, 1, int.MaxValue);
			AssetRules.Money(r, "AcquisitionCost", AcquisitionCost);
			AssetRules.Money(r, "PurchasePrice", PurchasePrice);
			AssetRules.Money(r, "MonthlyPayment", MonthlyPayment);
			AssetRules.Money(r, "MonthlyLeasePayment", MonthlyLeasePayment);
			AssetRules.IntRange(r, "StateId", StateId, AssetState.MinId, AssetState.MaxId);
			AssetRules.DateInRange(r, "AcquisitionDate", AcquisitionDate);
			AssetRules.DateInRange(r, "InServiceDate", InServiceDate);
			AssetRules.DateInRange(r, "RegistrationExpires", RegistrationExpires);
			AssetRules.DateInRange(r, "MeterReadingDate", MeterReadingDate);
			AssetRules.DateInRange(r, "TurnoverDate", TurnoverDate);
			AssetRules.IntRange(r, "Year", Year, CompanyAssetLimits.MinYear, CompanyAssetLimits.MaxYear);
			AssetRules.Text(r, "Make", Make, CompanyAssetLimits.Make);
			AssetRules.Text(r, "Model", Model, CompanyAssetLimits.Model);
			AssetRules.Text(r, "Trim", Trim, CompanyAssetLimits.Trim);
			AssetRules.Text(r, "BodyType", BodyType, CompanyAssetLimits.BodyType);
			AssetRules.Text(r, "Color", Color, CompanyAssetLimits.Color);
			AssetRules.Text(r, "Vendor", Vendor, CompanyAssetLimits.Vendor);
			AssetRules.Text(r, "EngineMake", EngineMake, CompanyAssetLimits.EngineMake);
			AssetRules.Text(r, "EngineModel", EngineModel, CompanyAssetLimits.EngineModel);
			AssetRules.Text(r, "EngineSerial", EngineSerial, CompanyAssetLimits.EngineSerial);
			AssetRules.Text(r, "Transmission", Transmission, CompanyAssetLimits.Transmission);
			AssetRules.Text(r, "Drivetrain", Drivetrain, CompanyAssetLimits.Drivetrain);
			AssetRules.Text(r, "FuelType", FuelType, CompanyAssetLimits.FuelType);
			AssetRules.Text(r, "TireFront", TireFront, CompanyAssetLimits.TireFront);
			AssetRules.Text(r, "TireRear", TireRear, CompanyAssetLimits.TireRear);
			AssetRules.Text(r, "Spare", Spare, CompanyAssetLimits.Spare);
			AssetRules.Text(r, "TrackSize", TrackSize, CompanyAssetLimits.TrackSize);
			AssetRules.Text(r, "TireManufacturer", TireManufacturer, CompanyAssetLimits.TireManufacturer);
			AssetRules.Text(r, "TireMake", TireMake, CompanyAssetLimits.TireMake);
			AssetRules.Text(r, "TireModel", TireModel, CompanyAssetLimits.TireModel);
			AssetRules.Text(r, "Notes", Notes, CompanyAssetLimits.Notes);
			AssetRules.Text(r, "Vin", Vin, CompanyAssetLimits.Vin);
			AssetRules.Text(r, "Plate", Plate, CompanyAssetLimits.Plate);
			AssetRules.Text(r, "PlateState", PlateState, CompanyAssetLimits.PlateState);
			AssetRules.PlateState(r, PlateState);
			AssetRules.IntRange(r, "VehicleClass", VehicleClass, 1, 8);
			AssetRules.IntRange(r, "Cylinders", Cylinders, 0, CompanyAssetLimits.MaxCylinders);
			AssetRules.IntRange(r, "Horsepower", Horsepower, 0, CompanyAssetLimits.MaxHorsepower);
			AssetRules.IntRange(r, "TurnoverNotifyDays", TurnoverNotifyDays, 0, CompanyAssetLimits.MaxNotifyDays);
			AssetRules.Measure(r, "DisplacementLitres", DisplacementLitres);
			AssetRules.Measure(r, "StartingMeters", StartingMeters);
			AssetRules.Measure(r, "StartingEngineSeconds", StartingEngineSeconds);
			AssetRules.Measure(r, "FuelCapacityLitres", FuelCapacityLitres);
			AssetRules.Measure(r, "DefCapacityLitres", DefCapacityLitres);
			AssetRules.Measure(r, "BatteryKwh", BatteryKwh);
			AssetRules.Measure(r, "CurbWeightKg", CurbWeightKg);
			AssetRules.Measure(r, "GvwrKg", GvwrKg);
			AssetRules.Measure(r, "PayloadKg", PayloadKg);
			AssetRules.Measure(r, "TowingCapacityKg", TowingCapacityKg);
			AssetRules.Measure(r, "WheelbaseMm", WheelbaseMm);
			AssetRules.Measure(r, "CargoVolumeLitres", CargoVolumeLitres);
			AssetRules.Measure(r, "LengthMm", LengthMm);
			AssetRules.Measure(r, "WidthMm", WidthMm);
			AssetRules.Measure(r, "HeightMm", HeightMm);
			AssetRules.Measure(r, "WheelSizeInches", WheelSizeInches);
			AssetRules.Measure(r, "TirePressureFrontKpa", TirePressureFrontKpa);
			AssetRules.Measure(r, "TirePressureRearKpa", TirePressureRearKpa);
			AssetRules.Measure(r, "TireStartMeters", TireStartMeters);
			AssetRules.Measure(r, "TireEndMeters", TireEndMeters);
			AssetRules.Measure(r, "TireStartEngineSeconds", TireStartEngineSeconds);
			AssetRules.Measure(r, "TireEndEngineSeconds", TireEndEngineSeconds);
			AssetRules.Measure(r, "ManualOdometerMeters", ManualOdometerMeters);
			AssetRules.Measure(r, "ManualEngineSeconds", ManualEngineSeconds);
			AssetRules.Measure(r, "LastServiceOdometerMeters", LastServiceOdometerMeters);
			AssetRules.Measure(r, "TurnoverMeters", TurnoverMeters);
			AssetRules.Measure(r, "TurnoverEngineSeconds", TurnoverEngineSeconds);
			AssetRules.IntRange(r, "PrimaryMeterKindId", PrimaryMeterKindId, AssetMeterKind.MinId, AssetMeterKind.MaxId);
			AssetRules.IntRange(r, "TurnoverKindId", TurnoverKindId, AssetTurnoverKind.MinId, AssetTurnoverKind.MaxId);
			AssetRules.AccessoryNames(r, Accessories);
			AssetWarrantyRules.Validate(r, Warranties);
			return r;
		}
	}
}
