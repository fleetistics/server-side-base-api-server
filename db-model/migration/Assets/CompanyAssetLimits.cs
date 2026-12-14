namespace db_model.Assets
{
	/// <summary>Text limits and numeric bounds of <see cref="CompanyAsset"/>, shared by the DTOs (api-server) and the column definitions (main-database).</summary>
	public static class CompanyAssetLimits
	{
		public const int AssetCode = 50;
		public const int Make = 50;
		public const int Model = 50;
		public const int Trim = 50;
		public const int BodyType = 30;
		public const int Color = 30;
		public const int Vin = 17;
		public const int Plate = 15;
		public const int PlateState = 2;
		public const int Vendor = 100;
		public const int EngineMake = 50;
		public const int EngineModel = 50;
		public const int EngineSerial = 50;
		public const int Transmission = 30;
		public const int Drivetrain = 30;
		public const int FuelType = 30;
		public const int TireFront = 30;
		public const int TireRear = 30;
		public const int Spare = 30;
		public const int TrackSize = 50;
		public const int TireManufacturer = 50;
		public const int TireMake = 50;
		public const int TireModel = 50;
		/// <summary>Bounded on purpose: free text only, there are no files for assets in this stage.</summary>
		public const int Notes = 4000;
		public const int AccessoryName = 60;
		public const int MaxAccessoriesPerAsset = 100;
		public const int MaxCatalogItems = 200;

		public const short MinYear = 1950;
		public const short MaxYear = 2099;
		/// <summary>Largest value of any stored measure (metres, seconds, litres, kg, mm, kPa, kWh).</summary>
		public const double MaxMeasure = 1_000_000_000;
		public const decimal MaxMoney = 9_999_999_999.99m;
		public const short MaxCylinders = 99;
		public const int MaxHorsepower = 99_999;
		public const int MaxNotifyDays = 3650;
	}
}
