namespace db_model.SalesManagement
{
	/// <summary>How warm a pipeline entry is.</summary>
	public class PipelineTemperature
	{
		public const short Hot = 1;
		public const short Warm = 2;
		public const short Cold = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
