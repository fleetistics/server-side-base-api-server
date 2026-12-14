namespace db_model.Assets
{
	/// <summary>The kind of a warranty (the design's list, in its order). Ids are fixed and never renumbered.</summary>
	public class AssetWarrantyType
	{
		public const short BumperToBumper = 1;
		public const short Powertrain = 2;
		public const short Standard = 3;
		public const short Extended = 4;
		public const short Emissions = 5;
		public const short CorrosionRust = 6;
		public const short HybridEvBattery = 7;
		public const short Engine = 8;
		public const short ComponentParts = 9;
		public const short ServiceContract = 10;
		public const short Other = 11;
		public const short MinId = 1;
		public const short MaxId = 11;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
