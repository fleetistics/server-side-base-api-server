namespace db_model.SalesManagement
{
	/// <summary>The stage of a company in the sales pipeline.</summary>
	public class PipelineStage
	{
		public const short Prospect = 1;
		public const short Lead = 2;
		public const short Customer = 3;
		public const short Inactive = 4;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>Prospect and Lead count as open pipeline.</summary>
		public bool IsOpen { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
