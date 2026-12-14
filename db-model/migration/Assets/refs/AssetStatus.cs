namespace db_model.Assets
{
	/// <summary>The status of a <see cref="CompanyAsset"/>. None is terminal: a Sold asset can be brought back by editing it. Sold assets are hidden by the portal unless asked for.</summary>
	public class AssetStatus
	{
		public const short Active = 1;
		public const short InShop = 2;
		public const short OutOfService = 3;
		public const short Sold = 4;
		public const short InStorage = 5;
		public const short MinId = 1;
		public const short MaxId = 5;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
