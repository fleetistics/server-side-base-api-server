namespace db_model.Assets
{
	/// <summary>Whether a <see cref="CompanyAsset"/> can be operated; an asset may have none. Independent of its status.</summary>
	public class AssetState
	{
		public const short Operational = 1;
		public const short OutOfService = 2;
		public const short EndOfLife = 3;
		public const short MinId = 1;
		public const short MaxId = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
