namespace db_model.FleetManagement
{
	/// <summary>The last maintenance order number of a company. Raised by one upsert inside the order's transaction.</summary>
	public class FleetWorkOrderCounter
	{
		public int CompanyId { get; set; }
		public int LastNumber { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
