namespace db_model.FleetManagement
{
	/// <summary>A crossing. The names are copies taken when it was detected, so later changes and deletions do not rewrite history.</summary>
	public class FleetGeofenceEvent
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Null once the zone is deleted.</summary>
		public int? GeofenceId { get; set; }
		public int CompanyAssetId { get; set; }
		public int? DriverUserId { get; set; }
		/// <summary><see cref="FleetGeofenceDirection"/>.</summary>
		public short DirectionId { get; set; }
		public bool IsAlert { get; set; }
		/// <summary>The time of the position, not of the check.</summary>
		public DateTime EventDate { get; set; }
		public DateTime CreationDate { get; set; }
		public required string GeofenceName { get; set; }
		public required string AssetCode { get; set; }
		public string? DriverName { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
