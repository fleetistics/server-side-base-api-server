namespace db_model.FleetManagement
{
	/// <summary>The newest position time the geofence check has processed for an asset. Only moves forward.</summary>
	public class FleetGeofenceAssetPosition
	{
		public int Id { get; set; }
		public int CompanyAssetId { get; set; }
		public int GpsDeviceId { get; set; }
		public DateTime PositionDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
