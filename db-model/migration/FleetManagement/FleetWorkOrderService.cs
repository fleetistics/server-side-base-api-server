namespace db_model.FleetManagement
{
	/// <summary>A service schedule covered by a maintenance order. A schedule is on at most one open order.</summary>
	public class FleetWorkOrderService
	{
		public int Id { get; set; }
		public int WorkOrderId { get; set; }
		public int ScheduleId { get; set; }
		/// <summary>True while the order is not Completed and not Archived.</summary>
		public bool IsOpen { get; set; }

		/// <summary>The schedule's Revision after this order's completion was applied; null while it is not applied.</summary>
		public int? AppliedRevision { get; set; }

		// The schedule's values before the completion was applied.
		public DateOnly? DateBefore { get; set; }
		public double? MetersBefore { get; set; }
		public double? EngineSecondsBefore { get; set; }
		public bool OdometerKeptBefore { get; set; }
		public bool EngineKeptBefore { get; set; }

		public DateTime LatestUpdate { get; set; }
	}
}
