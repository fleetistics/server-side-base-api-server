namespace db_model.FleetManagement
{
	/// <summary>Whether an asset in a zone's scope is inside it. Written on first sight and on a crossing only.</summary>
	public class FleetGeofenceState
	{
		public int Id { get; set; }
		public int GeofenceId { get; set; }
		public int CompanyAssetId { get; set; }
		/// <summary>The device the state was seen with; another device starts over.</summary>
		public int GpsDeviceId { get; set; }
		public bool IsInside { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
