using exs.commons.Json;

namespace api_server.FleetManagement
{
	/// <summary>
	/// One row of the list and of the export. State: 1 overdue, 2 due this week, 3 later, 4 no reading. Trigger: 1 Recurring (time), 2 Meter.
	/// Only the values of the interval that decides are sent: DueDate and DaysLeft, or RemainingMeters, or RemainingEngineSeconds (negative is over).
	/// </summary>
	public class ServiceScheduleRowDto
	{
		public int Id { get; set; }
		/// <summary>Shown as S-1.</summary>
		public int Number { get; set; }
		public int AssetId { get; set; }
		public required string AssetCode { get; set; }
		public required string Task { get; set; }
		public short? CategoryId { get; set; }
		public short PriorityId { get; set; }
		public decimal? EstimatedHours { get; set; }
		public bool IsActive { get; set; }
		public short State { get; set; }
		public short Trigger { get; set; }
		public DateOnly? DueDate { get; set; }
		public int? DaysLeft { get; set; }
		public double? RemainingMeters { get; set; }
		public double? RemainingEngineSeconds { get; set; }
		/// <summary>A distance interval without a current odometer reading.</summary>
		public bool NoOdometer { get; set; }
		/// <summary>An engine time interval without a current reading.</summary>
		public bool NoEngine { get; set; }
		/// <summary>The last completion had no reading, so the old starting point stayed.</summary>
		public bool OdometerKept { get; set; }
		public bool EngineKept { get; set; }
		/// <summary>The open maintenance order that covers the service.</summary>
		public int? OpenOrderId { get; set; }
		public int? OpenOrderNumber { get; set; }
		public required string Version { get; set; }
	}

	public class ServiceSchedulePageDto
	{
		public required List<ServiceScheduleRowDto> Items { get; set; }
		public int TotalMatching { get; set; }
		/// <summary>Of the pending services, not affected by search or the filter.</summary>
		public int OverdueCount { get; set; }
		public int DueWeekCount { get; set; }
	}

	public class ServiceScheduleExportDto
	{
		public required List<ServiceScheduleRowDto> Items { get; set; }
	}

	/// <summary>An order of the asset that can be archived with a new one.</summary>
	public class ServiceOrderChoiceDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public required string Title { get; set; }
		public short StatusId { get; set; }
		public short PriorityId { get; set; }
		public string? AssigneeName { get; set; }
		/// <summary>How many services the order covers; archiving it makes them pending again.</summary>
		public int ServiceCount { get; set; }
		public required string Version { get; set; }
	}

	/// <summary>What Generate Order offers for one pending service.</summary>
	public class ServiceOrderOptionsDto
	{
		public required ServiceScheduleRowDto Service { get; set; }
		/// <summary>The asset's other pending services, most urgent first.</summary>
		public required List<ServiceScheduleRowDto> Others { get; set; }
		/// <summary>The asset's Draft and Approved orders, newest first.</summary>
		public required List<ServiceOrderChoiceDto> Orders { get; set; }
	}

	/// <summary>The stored fields of a schedule, for its window.</summary>
	public class ServiceScheduleDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public int AssetId { get; set; }
		public required string AssetCode { get; set; }
		public required string Task { get; set; }
		public short? CategoryId { get; set; }
		public short PriorityId { get; set; }
		public decimal? EstimatedHours { get; set; }
		public bool IsActive { get; set; }
		public int? TimeValue { get; set; }
		/// <summary>1 days, 2 months.</summary>
		public short? TimeUnitId { get; set; }
		public double? DistanceIntervalMeters { get; set; }
		public double? EngineIntervalSeconds { get; set; }
		public DateOnly? LastServiceDate { get; set; }
		public double? LastServiceMeters { get; set; }
		public double? LastServiceEngineSeconds { get; set; }
		public bool OdometerKept { get; set; }
		public bool EngineKept { get; set; }
		public int? OpenOrderId { get; set; }
		public int? OpenOrderNumber { get; set; }
		/// <summary>Send it back with a change; a change by someone else since then is refused.</summary>
		public required string Version { get; set; }
	}

	/// <summary>A new schedule. Priority Medium and active when not sent. Each interval that is set needs its starting point.</summary>
	public class ServiceScheduleCreateDto
	{
		public int? AssetId { get; set; }
		public string? Task { get; set; }
		public short? CategoryId { get; set; }
		public short? PriorityId { get; set; }
		public decimal? EstimatedHours { get; set; }
		public bool? IsActive { get; set; }
		public int? TimeValue { get; set; }
		public short? TimeUnitId { get; set; }
		public double? DistanceIntervalMeters { get; set; }
		public double? EngineIntervalSeconds { get; set; }
		public DateOnly? LastServiceDate { get; set; }
		public double? LastServiceMeters { get; set; }
		public double? LastServiceEngineSeconds { get; set; }
	}

	/// <summary>Only the fields sent change; the asset cannot change. Version is the schedule's as loaded.</summary>
	public class ServiceSchedulePatchDto
	{
		public string? Version { get; set; }
		public Optional<string> Task { get; set; }
		public Optional<short?> CategoryId { get; set; }
		public Optional<short> PriorityId { get; set; }
		public Optional<decimal?> EstimatedHours { get; set; }
		public Optional<bool> IsActive { get; set; }
		public Optional<int?> TimeValue { get; set; }
		public Optional<short?> TimeUnitId { get; set; }
		public Optional<double?> DistanceIntervalMeters { get; set; }
		public Optional<double?> EngineIntervalSeconds { get; set; }
		public Optional<DateOnly?> LastServiceDate { get; set; }
		public Optional<double?> LastServiceMeters { get; set; }
		public Optional<double?> LastServiceEngineSeconds { get; set; }
	}
}
