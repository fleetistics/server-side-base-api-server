namespace db_model.FleetManagement
{
	/// <summary>One period an order had its asset out of service. At most one is open (EndDate null) per order.</summary>
	public class FleetWorkOrderOutOfService
	{
		public int Id { get; set; }
		public int WorkOrderId { get; set; }
		public DateTime StartDate { get; set; }
		public int StartedByUserId { get; set; }
		public DateTime? EndDate { get; set; }
		public int? EndedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
