namespace db_model.FleetManagement
{
	/// <summary>A chosen asset of a zone with AppliesTo = Assets.</summary>
	public class FleetGeofence2CompanyAsset
	{
		public int Id { get; set; }
		public int GeofenceId { get; set; }
		public int CompanyAssetId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
