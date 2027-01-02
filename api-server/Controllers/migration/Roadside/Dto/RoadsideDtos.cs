namespace api_server.Roadside
{
	public class RoadsideFileDto
	{
		public int Id { get; set; }
		/// <summary>1 photo, 2 video, 3 PDF.</summary>
		public short KindId { get; set; }
		public string Name { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
	}

	public class RoadsideEventDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public int AssetId { get; set; }
		/// <summary>The GPS unit of the event's asset, to match it to a vehicle already on the caller's map.</summary>
		public int? GpsDeviceId { get; set; }
		public string AssetCode { get; set; } = default!;
		/// <summary>Year, make and model, as far as known.</summary>
		public string? AssetName { get; set; }
		public int? DriverUserId { get; set; }
		public string? DriverName { get; set; }
		public string? DriverPhone { get; set; }
		public short TypeId { get; set; }
		public string Location { get; set; } = default!;
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public string? MileMarker { get; set; }
		public string? CustomerJob { get; set; }
		public bool WarningLights { get; set; }
		public bool ObjectInRoad { get; set; }
		public bool LaneBlocked { get; set; }
		public string? Notes { get; set; }
		/// <summary>1 Active, 2 Acknowledged, 3 Dispatched, 4 Resolved, 5 Cancelled.</summary>
		public short StatusId { get; set; }
		public string? Provider { get; set; }
		public DateTime? ExpectedArrival { get; set; }
		public int? WorkOrderId { get; set; }
		public int? WorkOrderNumber { get; set; }
		public decimal? Cost { get; set; }
		public int? DowntimeMinutes { get; set; }
		public string? Outcome { get; set; }
		public string? CancelReason { get; set; }
		public DateTime CreationDate { get; set; }
		public string? CreatedByName { get; set; }
		public DateTime? AcknowledgedDate { get; set; }
		public string? AcknowledgedByName { get; set; }
		public DateTime? DispatchedDate { get; set; }
		public string? DispatchedByName { get; set; }
		public DateTime? ResolvedDate { get; set; }
		public string? ResolvedByName { get; set; }
		public DateTime? CancelledDate { get; set; }
		public string? CancelledByName { get; set; }
		public string Version { get; set; } = default!;
		/// <summary>Only in the answer for one event.</summary>
		public List<RoadsideFileDto> Files { get; set; } = [];
	}

	public class RoadsideBoardDto
	{
		/// <summary>Every open event, newest first.</summary>
		public List<RoadsideEventDto> Events { get; set; } = [];
		public int ActiveNow { get; set; }
		public int Dispatched { get; set; }
		/// <summary>Events of the last 30 company days, today included; cancelled ones are not counted.</summary>
		public int Events30Days { get; set; }
		/// <summary>The first and the last of those company days, as the log takes them.</summary>
		public DateOnly EventsFrom { get; set; }
		public DateOnly EventsTo { get; set; }
		/// <summary>Start to acknowledged, over those of the same events that were acknowledged; null when none was.</summary>
		public int? AverageResponseMinutes { get; set; }
	}

	public class RoadsidePositionDto
	{
		public double Latitude { get; set; }
		public double Longitude { get; set; }
		public DateTime Date { get; set; }
	}

	public class RoadsideEventCreateDto
	{
		public int? AssetId { get; set; }
		public short? TypeId { get; set; }
		public string? Location { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public int? DriverUserId { get; set; }
		public string? DriverPhone { get; set; }
		public string? MileMarker { get; set; }
		public string? CustomerJob { get; set; }
		public bool WarningLights { get; set; }
		public bool ObjectInRoad { get; set; }
		public bool LaneBlocked { get; set; }
		public string? Notes { get; set; }
	}

	public class RoadsideStepDto
	{
		public string? Version { get; set; }
	}

	public class RoadsideDispatchDto : RoadsideStepDto
	{
		public string? Provider { get; set; }
		/// <summary>Date and time of the company's time zone; both or neither.</summary>
		public DateOnly? ExpectedDate { get; set; }
		public TimeOnly? ExpectedTime { get; set; }
		public bool CreateWorkOrder { get; set; }
	}

	public class RoadsideResolveDto : RoadsideStepDto
	{
		public decimal? Cost { get; set; }
		public int? DowntimeMinutes { get; set; }
		public string? Outcome { get; set; }
	}

	public class RoadsideCancelDto : RoadsideStepDto
	{
		public string? Reason { get; set; }
	}
}
