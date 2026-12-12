namespace db_model.Assets
{
	/// <summary>What kind of asset a <see cref="CompanyAsset"/> is. Ids are the contract with the code and are never renumbered.</summary>
	public class AssetType
	{
		public const short Vehicle = 1;
		public const short Trailer = 2;
		public const short Equipment = 3;
		public const short MobileApp = 4;
		public const short ThirdParty = 5;
		public const short NonPowered = 6;
		public const short MinId = 1;
		public const short MaxId = 6;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
