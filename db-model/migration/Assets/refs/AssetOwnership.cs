namespace db_model.Assets
{
	/// <summary>How the company holds a <see cref="CompanyAsset"/>.</summary>
	public class AssetOwnership
	{
		public const short Owned = 1;
		public const short Leased = 2;
		public const short Rented = 3;
		public const short Loaner = 4;
		public const short SubContracted = 5;
		public const short MinId = 1;
		public const short MaxId = 5;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
