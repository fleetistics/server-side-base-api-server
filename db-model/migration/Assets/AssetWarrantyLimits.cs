namespace db_model.Assets
{
	/// <summary>Text lengths and bounds of <see cref="AssetWarranty"/>, shared by the column configuration and the DTO rules.</summary>
	public static class AssetWarrantyLimits
	{
		public const int Provider = 100;
		public const int PolicyNumber = 50;
		public const int Notes = 1000;
		public const int MaxPerAsset = 20;
		/// <summary>Largest stored distance (metres) or engine time (seconds).</summary>
		public const double MaxMeasure = CompanyAssetLimits.MaxMeasure;
	}
}
