using System.ComponentModel.DataAnnotations;
using api_server.core;
using db_model.Assets;
using exs.commons.Json;

namespace api_server.Assets
{
	/// <summary>
	/// Partial update of an asset: only the fields sent are changed. A nullable field sent as null is cleared. AssetCode, AssetTypeId, StatusId and OwnershipId cannot be null.
	/// Accessories, when sent, replace the asset's list.
	/// </summary>
	public class AssetPatchDto : IValidatableObject
	{
		public Optional<string> AssetCode { get; set; }
		/// <summary>The fleet group; null takes the asset out of its group.</summary>
		public Optional<int?> FleetGroupId { get; set; }
		public Optional<short> AssetTypeId { get; set; }
		public Optional<short> StatusId { get; set; }
		public Optional<short> OwnershipId { get; set; }
		public Optional<int?> OrgUnitId { get; set; }
		public Optional<int?> GpsDeviceId { get; set; }
		public Optional<int?> DriverUserId { get; set; }
		public Optional<decimal?> AcquisitionCost { get; set; }
		public Optional<decimal?> PurchasePrice { get; set; }
		public Optional<decimal?> MonthlyPayment { get; set; }
		public Optional<decimal?> MonthlyLeasePayment { get; set; }
		public Optional<short?> StateId { get; set; }
		public Optional<DateOnly?> AcquisitionDate { get; set; }
		public Optional<DateOnly?> InServiceDate { get; set; }
		public Optional<DateOnly?> RegistrationExpires { get; set; }
		public Optional<DateOnly?> MeterReadingDate { get; set; }
		public Optional<DateOnly?> TurnoverDate { get; set; }
		public Optional<short?> Year { get; set; }
		public Optional<string?> Make { get; set; }
		public Optional<string?> Model { get; set; }
		public Optional<string?> Trim { get; set; }
		public Optional<string?> BodyType { get; set; }
		public Optional<string?> Color { get; set; }
		public Optional<string?> Vendor { get; set; }
		public Optional<string?> EngineMake { get; set; }
		public Optional<string?> EngineModel { get; set; }
		public Optional<string?> EngineSerial { get; set; }
		public Optional<string?> Transmission { get; set; }
		public Optional<string?> Drivetrain { get; set; }
		public Optional<string?> FuelType { get; set; }
		public Optional<string?> TireFront { get; set; }
		public Optional<string?> TireRear { get; set; }
		public Optional<string?> Spare { get; set; }
		public Optional<string?> TrackSize { get; set; }
		public Optional<string?> TireManufacturer { get; set; }
		public Optional<string?> TireMake { get; set; }
		public Optional<string?> TireModel { get; set; }
		public Optional<string?> Notes { get; set; }
		public Optional<string?> Vin { get; set; }
		public Optional<string?> Plate { get; set; }
		public Optional<string?> PlateState { get; set; }
		public Optional<short?> VehicleClass { get; set; }
		public Optional<short?> Cylinders { get; set; }
		public Optional<int?> Horsepower { get; set; }
		public Optional<int?> TurnoverNotifyDays { get; set; }
		public Optional<double?> DisplacementLitres { get; set; }
		public Optional<double?> StartingMeters { get; set; }
		public Optional<double?> StartingEngineSeconds { get; set; }
		public Optional<double?> FuelCapacityLitres { get; set; }
		public Optional<double?> DefCapacityLitres { get; set; }
		public Optional<double?> BatteryKwh { get; set; }
		public Optional<double?> CurbWeightKg { get; set; }
		public Optional<double?> GvwrKg { get; set; }
		public Optional<double?> PayloadKg { get; set; }
		public Optional<double?> TowingCapacityKg { get; set; }
		public Optional<double?> WheelbaseMm { get; set; }
		public Optional<double?> CargoVolumeLitres { get; set; }
		public Optional<double?> LengthMm { get; set; }
		public Optional<double?> WidthMm { get; set; }
		public Optional<double?> HeightMm { get; set; }
		public Optional<double?> WheelSizeInches { get; set; }
		public Optional<double?> TirePressureFrontKpa { get; set; }
		public Optional<double?> TirePressureRearKpa { get; set; }
		public Optional<double?> TireStartMeters { get; set; }
		public Optional<double?> TireEndMeters { get; set; }
		public Optional<double?> TireStartEngineSeconds { get; set; }
		public Optional<double?> TireEndEngineSeconds { get; set; }
		public Optional<double?> ManualOdometerMeters { get; set; }
		public Optional<double?> ManualEngineSeconds { get; set; }
		public Optional<double?> LastServiceOdometerMeters { get; set; }
		public Optional<double?> TurnoverMeters { get; set; }
		public Optional<double?> TurnoverEngineSeconds { get; set; }
		public Optional<short?> PrimaryMeterKindId { get; set; }
		public Optional<short?> TurnoverKindId { get; set; }
		public Optional<List<string>> Accessories { get; set; }

		/// <summary>The full list of the asset's warranties: an id keeps and updates that row, no id adds one, a stored row that is missing is deleted. Not sent = unchanged; [] removes all.</summary>
		public Optional<List<AssetWarrantyInputDto>> Warranties { get; set; }

		// Optional<T> skips the implicit attribute checks, so every rule is written here.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			var r = new List<ValidationResult>();
			if (AssetCode.IsSet) AssetRules.Code(r, AssetCode.Value);
			if (FleetGroupId.IsSet) AssetRules.IntRange(r, "FleetGroupId", FleetGroupId.Value, 1, int.MaxValue);
			if (AssetTypeId.IsSet) AssetRules.IntRange(r, "AssetTypeId", AssetTypeId.Value, AssetType.MinId, AssetType.MaxId);
			if (StatusId.IsSet) AssetRules.IntRange(r, "StatusId", StatusId.Value, AssetStatus.MinId, AssetStatus.MaxId);
			if (OwnershipId.IsSet) AssetRules.IntRange(r, "OwnershipId", OwnershipId.Value, AssetOwnership.MinId, AssetOwnership.MaxId);
			AssetRules.IntRange(r, "OrgUnitId", OrgUnitId.IsSet ? OrgUnitId.Value : null, 1, int.MaxValue);
			AssetRules.IntRange(r, "GpsDeviceId", GpsDeviceId.IsSet ? GpsDeviceId.Value : null, 1, int.MaxValue);
			AssetRules.IntRange(r, "DriverUserId", DriverUserId.IsSet ? DriverUserId.Value : null, 1, int.MaxValue);
			AssetRules.Money(r, "AcquisitionCost", (AcquisitionCost.IsSet ? AcquisitionCost.Value : null));
			AssetRules.Money(r, "PurchasePrice", (PurchasePrice.IsSet ? PurchasePrice.Value : null));
			AssetRules.Money(r, "MonthlyPayment", (MonthlyPayment.IsSet ? MonthlyPayment.Value : null));
			AssetRules.Money(r, "MonthlyLeasePayment", (MonthlyLeasePayment.IsSet ? MonthlyLeasePayment.Value : null));
			AssetRules.IntRange(r, "StateId", StateId.IsSet ? StateId.Value : null, AssetState.MinId, AssetState.MaxId);
			AssetRules.DateInRange(r, "AcquisitionDate", (AcquisitionDate.IsSet ? AcquisitionDate.Value : null));
			AssetRules.DateInRange(r, "InServiceDate", (InServiceDate.IsSet ? InServiceDate.Value : null));
			AssetRules.DateInRange(r, "RegistrationExpires", (RegistrationExpires.IsSet ? RegistrationExpires.Value : null));
			AssetRules.DateInRange(r, "MeterReadingDate", (MeterReadingDate.IsSet ? MeterReadingDate.Value : null));
			AssetRules.DateInRange(r, "TurnoverDate", (TurnoverDate.IsSet ? TurnoverDate.Value : null));
			AssetRules.IntRange(r, "Year", (Year.IsSet ? Year.Value : null), CompanyAssetLimits.MinYear, CompanyAssetLimits.MaxYear);
			AssetRules.Text(r, "Make", (Make.IsSet ? Make.Value : null), CompanyAssetLimits.Make);
			AssetRules.Text(r, "Model", (Model.IsSet ? Model.Value : null), CompanyAssetLimits.Model);
			AssetRules.Text(r, "Trim", (Trim.IsSet ? Trim.Value : null), CompanyAssetLimits.Trim);
			AssetRules.Text(r, "BodyType", (BodyType.IsSet ? BodyType.Value : null), CompanyAssetLimits.BodyType);
			AssetRules.Text(r, "Color", (Color.IsSet ? Color.Value : null), CompanyAssetLimits.Color);
			AssetRules.Text(r, "Vendor", (Vendor.IsSet ? Vendor.Value : null), CompanyAssetLimits.Vendor);
			AssetRules.Text(r, "EngineMake", (EngineMake.IsSet ? EngineMake.Value : null), CompanyAssetLimits.EngineMake);
			AssetRules.Text(r, "EngineModel", (EngineModel.IsSet ? EngineModel.Value : null), CompanyAssetLimits.EngineModel);
			AssetRules.Text(r, "EngineSerial", (EngineSerial.IsSet ? EngineSerial.Value : null), CompanyAssetLimits.EngineSerial);
			AssetRules.Text(r, "Transmission", (Transmission.IsSet ? Transmission.Value : null), CompanyAssetLimits.Transmission);
			AssetRules.Text(r, "Drivetrain", (Drivetrain.IsSet ? Drivetrain.Value : null), CompanyAssetLimits.Drivetrain);
			AssetRules.Text(r, "FuelType", (FuelType.IsSet ? FuelType.Value : null), CompanyAssetLimits.FuelType);
			AssetRules.Text(r, "TireFront", (TireFront.IsSet ? TireFront.Value : null), CompanyAssetLimits.TireFront);
			AssetRules.Text(r, "TireRear", (TireRear.IsSet ? TireRear.Value : null), CompanyAssetLimits.TireRear);
			AssetRules.Text(r, "Spare", (Spare.IsSet ? Spare.Value : null), CompanyAssetLimits.Spare);
			AssetRules.Text(r, "TrackSize", (TrackSize.IsSet ? TrackSize.Value : null), CompanyAssetLimits.TrackSize);
			AssetRules.Text(r, "TireManufacturer", (TireManufacturer.IsSet ? TireManufacturer.Value : null), CompanyAssetLimits.TireManufacturer);
			AssetRules.Text(r, "TireMake", (TireMake.IsSet ? TireMake.Value : null), CompanyAssetLimits.TireMake);
			AssetRules.Text(r, "TireModel", (TireModel.IsSet ? TireModel.Value : null), CompanyAssetLimits.TireModel);
			AssetRules.Text(r, "Notes", (Notes.IsSet ? Notes.Value : null), CompanyAssetLimits.Notes);
			AssetRules.Text(r, "Vin", (Vin.IsSet ? Vin.Value : null), CompanyAssetLimits.Vin);
			AssetRules.Text(r, "Plate", (Plate.IsSet ? Plate.Value : null), CompanyAssetLimits.Plate);
			AssetRules.Text(r, "PlateState", (PlateState.IsSet ? PlateState.Value : null), CompanyAssetLimits.PlateState);
			AssetRules.PlateState(r, (PlateState.IsSet ? PlateState.Value : null));
			AssetRules.IntRange(r, "VehicleClass", (VehicleClass.IsSet ? VehicleClass.Value : null), 1, 8);
			AssetRules.IntRange(r, "Cylinders", (Cylinders.IsSet ? Cylinders.Value : null), 0, CompanyAssetLimits.MaxCylinders);
			AssetRules.IntRange(r, "Horsepower", (Horsepower.IsSet ? Horsepower.Value : null), 0, CompanyAssetLimits.MaxHorsepower);
			AssetRules.IntRange(r, "TurnoverNotifyDays", (TurnoverNotifyDays.IsSet ? TurnoverNotifyDays.Value : null), 0, CompanyAssetLimits.MaxNotifyDays);
			AssetRules.Measure(r, "DisplacementLitres", (DisplacementLitres.IsSet ? DisplacementLitres.Value : null));
			AssetRules.Measure(r, "StartingMeters", (StartingMeters.IsSet ? StartingMeters.Value : null));
			AssetRules.Measure(r, "StartingEngineSeconds", (StartingEngineSeconds.IsSet ? StartingEngineSeconds.Value : null));
			AssetRules.Measure(r, "FuelCapacityLitres", (FuelCapacityLitres.IsSet ? FuelCapacityLitres.Value : null));
			AssetRules.Measure(r, "DefCapacityLitres", (DefCapacityLitres.IsSet ? DefCapacityLitres.Value : null));
			AssetRules.Measure(r, "BatteryKwh", (BatteryKwh.IsSet ? BatteryKwh.Value : null));
			AssetRules.Measure(r, "CurbWeightKg", (CurbWeightKg.IsSet ? CurbWeightKg.Value : null));
			AssetRules.Measure(r, "GvwrKg", (GvwrKg.IsSet ? GvwrKg.Value : null));
			AssetRules.Measure(r, "PayloadKg", (PayloadKg.IsSet ? PayloadKg.Value : null));
			AssetRules.Measure(r, "TowingCapacityKg", (TowingCapacityKg.IsSet ? TowingCapacityKg.Value : null));
			AssetRules.Measure(r, "WheelbaseMm", (WheelbaseMm.IsSet ? WheelbaseMm.Value : null));
			AssetRules.Measure(r, "CargoVolumeLitres", (CargoVolumeLitres.IsSet ? CargoVolumeLitres.Value : null));
			AssetRules.Measure(r, "LengthMm", (LengthMm.IsSet ? LengthMm.Value : null));
			AssetRules.Measure(r, "WidthMm", (WidthMm.IsSet ? WidthMm.Value : null));
			AssetRules.Measure(r, "HeightMm", (HeightMm.IsSet ? HeightMm.Value : null));
			AssetRules.Measure(r, "WheelSizeInches", (WheelSizeInches.IsSet ? WheelSizeInches.Value : null));
			AssetRules.Measure(r, "TirePressureFrontKpa", (TirePressureFrontKpa.IsSet ? TirePressureFrontKpa.Value : null));
			AssetRules.Measure(r, "TirePressureRearKpa", (TirePressureRearKpa.IsSet ? TirePressureRearKpa.Value : null));
			AssetRules.Measure(r, "TireStartMeters", (TireStartMeters.IsSet ? TireStartMeters.Value : null));
			AssetRules.Measure(r, "TireEndMeters", (TireEndMeters.IsSet ? TireEndMeters.Value : null));
			AssetRules.Measure(r, "TireStartEngineSeconds", (TireStartEngineSeconds.IsSet ? TireStartEngineSeconds.Value : null));
			AssetRules.Measure(r, "TireEndEngineSeconds", (TireEndEngineSeconds.IsSet ? TireEndEngineSeconds.Value : null));
			AssetRules.Measure(r, "ManualOdometerMeters", (ManualOdometerMeters.IsSet ? ManualOdometerMeters.Value : null));
			AssetRules.Measure(r, "ManualEngineSeconds", (ManualEngineSeconds.IsSet ? ManualEngineSeconds.Value : null));
			AssetRules.Measure(r, "LastServiceOdometerMeters", (LastServiceOdometerMeters.IsSet ? LastServiceOdometerMeters.Value : null));
			AssetRules.Measure(r, "TurnoverMeters", (TurnoverMeters.IsSet ? TurnoverMeters.Value : null));
			AssetRules.Measure(r, "TurnoverEngineSeconds", (TurnoverEngineSeconds.IsSet ? TurnoverEngineSeconds.Value : null));
			AssetRules.IntRange(r, "PrimaryMeterKindId", (PrimaryMeterKindId.IsSet ? PrimaryMeterKindId.Value : null), AssetMeterKind.MinId, AssetMeterKind.MaxId);
			AssetRules.IntRange(r, "TurnoverKindId", (TurnoverKindId.IsSet ? TurnoverKindId.Value : null), AssetTurnoverKind.MinId, AssetTurnoverKind.MaxId);
			if (Accessories.IsSet) AssetRules.AccessoryNames(r, Accessories.Value ?? new List<string>());
			if (Warranties.IsSet)
			{
				if (Warranties.Value == null) r.Add(new ValidationResult("Warranties cannot be null; send an empty list to remove all.", ["Warranties"]));
				else AssetWarrantyRules.Validate(r, Warranties.Value);
			}
			return r;
		}
	}
}
