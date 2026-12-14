namespace db_model.Assets
{
	/// <summary>Which meter is the primary one of an asset.</summary>
	public class AssetMeterKind
	{
		public const short Odometer = 1;
		public const short EngineHours = 2;
		public const short Energy = 3;
		public const short MinId = 1;
		public const short MaxId = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
