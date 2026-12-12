namespace db_model.SalesManagement
{
	/// <summary>A Contacts company in the owner company's sales pipeline. At most one per owner and company. Holds only what Contacts does not have.</summary>
	public class PipelineEntry
	{
		public int Id { get; set; }
		/// <summary>The caller's company. Every query filters by it.</summary>
		public int OwnerCompanyId { get; set; }
		/// <summary>A Contacts company of the owner.</summary>
		public int CompanyId { get; set; }
		public short StageId { get; set; }
		public short TemperatureId { get; set; }
		public decimal EstimatedValue { get; set; }
		public string? Notes { get; set; }
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
