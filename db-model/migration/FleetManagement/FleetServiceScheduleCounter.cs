namespace db_model.FleetManagement
{
	/// <summary>The last service schedule number of a company.</summary>
	public class FleetServiceScheduleCounter
	{
		public int CompanyId { get; set; }
		public int LastNumber { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
