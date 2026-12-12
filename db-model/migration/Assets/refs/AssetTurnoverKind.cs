namespace db_model.Assets
{
	/// <summary>What an asset's turnover (replacement review) threshold is measured by.</summary>
	public class AssetTurnoverKind
	{
		public const short Distance = 1;
		public const short Date = 2;
		public const short EngineHours = 3;
		public const short MinId = 1;
		public const short MaxId = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
