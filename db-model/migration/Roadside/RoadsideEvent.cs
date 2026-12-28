using NetTopologySuite.Geometries;

namespace db_model.Roadside
{
	/// <summary>A vehicle stopped at the roadside, entered by dispatch. Nothing is removed: an event entered by mistake is cancelled.</summary>
	public class RoadsideEvent
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Per company from 1001, shown as RS-1001.</summary>
		public int Number { get; set; }
		public int CompanyAssetId { get; set; }
		public int? DriverUserId { get; set; }
		public string? DriverPhone { get; set; }
		/// <summary>See <see cref="RoadsideType"/>.</summary>
		public short TypeId { get; set; }
		public string Location { get; set; } = default!;
		public Point? Point { get; set; }
		public string? MileMarker { get; set; }
		public string? CustomerJob { get; set; }
		public bool WarningLights { get; set; }
		public bool ObjectInRoad { get; set; }
		public bool LaneBlocked { get; set; }
		public string? Notes { get; set; }
		/// <summary>See <see cref="RoadsideStatus"/>.</summary>
		public short StatusId { get; set; }
		public string? Provider { get; set; }
		public DateTime? ExpectedArrival { get; set; }
		public int? WorkOrderId { get; set; }
		public decimal? Cost { get; set; }
		public int? DowntimeMinutes { get; set; }
		public string? Outcome { get; set; }
		public string? CancelReason { get; set; }

		/// <summary>The start of the event.</summary>
		public DateTime CreationDate { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime? AcknowledgedDate { get; set; }
		public int? AcknowledgedByUserId { get; set; }
		public DateTime? DispatchedDate { get; set; }
		public int? DispatchedByUserId { get; set; }
		public DateTime? ResolvedDate { get; set; }
		public int? ResolvedByUserId { get; set; }
		public DateTime? CancelledDate { get; set; }
		public int? CancelledByUserId { get; set; }
		/// <summary>The version of the row.</summary>
		public DateTime LatestUpdate { get; set; }
	}
}
