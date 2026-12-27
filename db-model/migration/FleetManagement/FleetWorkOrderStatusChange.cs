namespace db_model.FleetManagement
{
	/// <summary>History for the technician reports: one row on create (FromStatusId null) and one per real change of status.</summary>
	public class FleetWorkOrderStatusChange
	{
		public int Id { get; set; }
		public int WorkOrderId { get; set; }
		public short? FromStatusId { get; set; }
		public short ToStatusId { get; set; }
		/// <summary>The assignee at that moment.</summary>
		public int? AssigneeUserId { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
