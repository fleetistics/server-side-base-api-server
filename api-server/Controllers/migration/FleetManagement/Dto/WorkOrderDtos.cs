using System.ComponentModel.DataAnnotations;
using exs.commons.Json;

namespace api_server.FleetManagement
{
	/// <summary>One row of the list and of the export.</summary>
	public class WorkOrderRowDto
	{
		public int Id { get; set; }
		/// <summary>Shown as WO-1001.</summary>
		public int Number { get; set; }
		public int AssetId { get; set; }
		public required string AssetCode { get; set; }
		public required string Title { get; set; }
		public short PriorityId { get; set; }
		public int? AssigneeUserId { get; set; }
		public string? AssigneeName { get; set; }
		public short? SourceId { get; set; }
		public DateOnly? DueDate { get; set; }
		public short StatusId { get; set; }
		public bool IsOutOfService { get; set; }
		/// <summary>The same value as the order's, so a row can be changed without loading the order.</summary>
		public required string Version { get; set; }
	}

	public class WorkOrderPageDto
	{
		public required List<WorkOrderRowDto> Items { get; set; }
		public int TotalMatching { get; set; }
		/// <summary>With the asset filter: the matching orders that are neither completed nor archived.</summary>
		public int? OpenMatching { get; set; }
	}

	public class WorkOrderExportDto
	{
		public required List<WorkOrderRowDto> Items { get; set; }
	}

	public class WorkOrderStatusCountDto
	{
		public short StatusId { get; set; }
		public int Count { get; set; }
	}

	public class WorkOrderSummaryDto
	{
		public int Total { get; set; }
		/// <summary>Every status, also those with no order.</summary>
		public required List<WorkOrderStatusCountDto> Statuses { get; set; }
	}

	public class WorkOrderPhotoDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public long SizeBytes { get; set; }
	}

	/// <summary>A service schedule an order covers.</summary>
	public class WorkOrderServiceDto
	{
		public int ScheduleId { get; set; }
		/// <summary>Shown as S-1.</summary>
		public int Number { get; set; }
		public required string Task { get; set; }
	}

	public class WorkOrderDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public int AssetId { get; set; }
		public required string AssetCode { get; set; }
		public required string Title { get; set; }
		public short StatusId { get; set; }
		public short PriorityId { get; set; }
		public short? SourceId { get; set; }
		public short? CategoryId { get; set; }
		public short RepairTypeId { get; set; }
		public short ServiceLocationId { get; set; }
		public string? Vendor { get; set; }
		public string? PoNumber { get; set; }
		public DateOnly? DueDate { get; set; }
		public DateOnly? ScheduledDate { get; set; }
		public TimeOnly? ScheduledTime { get; set; }
		public int? AssigneeUserId { get; set; }
		public string? AssigneeName { get; set; }
		/// <summary>False for an assignee who is no longer an active member; absent without an assignee.</summary>
		public bool? AssigneeActive { get; set; }
		public bool IsOutOfService { get; set; }
		public decimal? EstimatedHours { get; set; }
		public decimal? ActualHours { get; set; }
		public decimal? EstimatedParts { get; set; }
		public decimal? EstimatedLabor { get; set; }
		public decimal? ActualParts { get; set; }
		public decimal? ActualLabor { get; set; }
		public string? Description { get; set; }
		public required List<short> SymptomIds { get; set; }
		public string? DtcCodes { get; set; }
		public string? CompletionNotes { get; set; }
		public double? MeterMeters { get; set; }
		public double? MeterEngineSeconds { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime? CompletedDate { get; set; }
		public required List<WorkOrderPhotoDto> Photos { get; set; }
		/// <summary>The service schedules the order covers.</summary>
		public required List<WorkOrderServiceDto> Services { get; set; }
		/// <summary>Send it back with a change; a change by someone else since then is refused.</summary>
		public required string Version { get; set; }
	}

	public class WorkOrderAssetDto
	{
		public int AssetId { get; set; }
		public required string AssetCode { get; set; }
		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public string? Vin { get; set; }
		public bool IsSold { get; set; }
		public double? OdometerMeters { get; set; }
		public double? EngineSeconds { get; set; }
		public int OpenCount { get; set; }
		/// <summary>The latest completed order of the asset.</summary>
		public DateTime? LastServiceDate { get; set; }
		public int? LastServiceNumber { get; set; }
		/// <summary>Open first, then newest; at most 50.</summary>
		public required List<WorkOrderRowDto> Orders { get; set; }
		public int TotalOrders { get; set; }
	}

	/// <summary>A new order. Status Draft, priority Medium, repair type Preventive Maintenance and service location In-Shop when not sent.</summary>
	public class WorkOrderCreateDto : IValidatableObject
	{
		public int? AssetId { get; set; }
		public string? Title { get; set; }
		public short? StatusId { get; set; }
		public short? PriorityId { get; set; }
		public short? SourceId { get; set; }
		public short? CategoryId { get; set; }
		public short? RepairTypeId { get; set; }
		public short? ServiceLocationId { get; set; }
		public string? Vendor { get; set; }
		public string? PoNumber { get; set; }
		public DateOnly? DueDate { get; set; }
		public DateOnly? ScheduledDate { get; set; }
		public TimeOnly? ScheduledTime { get; set; }
		public int? AssigneeUserId { get; set; }
		public bool? IsOutOfService { get; set; }
		public decimal? EstimatedHours { get; set; }
		public decimal? EstimatedParts { get; set; }
		public decimal? EstimatedLabor { get; set; }
		public string? Description { get; set; }
		public List<short>? SymptomIds { get; set; }
		public string? DtcCodes { get; set; }
		public double? MeterMeters { get; set; }
		public double? MeterEngineSeconds { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => WorkOrderRules.Validate(this);
	}

	/// <summary>An order to archive with a new one, with its Version as loaded.</summary>
	public class WorkOrderArchiveDto
	{
		public int Id { get; set; }
		public string? Version { get; set; }
	}

	/// <summary>
	/// A new order for service schedules of one asset, the chosen one first. Status is Draft (default) or Approved. The server sets the asset, the category
	/// (the chosen service's) and the source Preventive Maintenance.
	/// </summary>
	public class WorkOrderFromServicesDto : WorkOrderCreateDto, IValidatableObject
	{
		public List<int>? ScheduleIds { get; set; }
		public List<WorkOrderArchiveDto?>? Archive { get; set; }

		public new IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => WorkOrderRules.Validate(this);
	}

	/// <summary>Only the fields sent change. Version is the order's as loaded. ActionId (1 Schedule, 2 Send to Technician, 3 Complete, 4 Archive) runs after a sent status, it does not replace it.</summary>
	public class WorkOrderPatchDto : IValidatableObject
	{
		public string? Version { get; set; }
		public short? ActionId { get; set; }
		public Optional<int> AssetId { get; set; }
		public Optional<string> Title { get; set; }
		public Optional<short> StatusId { get; set; }
		public Optional<short> PriorityId { get; set; }
		public Optional<short?> SourceId { get; set; }
		public Optional<short?> CategoryId { get; set; }
		public Optional<short> RepairTypeId { get; set; }
		public Optional<short> ServiceLocationId { get; set; }
		public Optional<string?> Vendor { get; set; }
		public Optional<string?> PoNumber { get; set; }
		public Optional<DateOnly?> DueDate { get; set; }
		public Optional<DateOnly?> ScheduledDate { get; set; }
		public Optional<TimeOnly?> ScheduledTime { get; set; }
		public Optional<int?> AssigneeUserId { get; set; }
		public Optional<bool> IsOutOfService { get; set; }
		public Optional<decimal?> EstimatedHours { get; set; }
		public Optional<decimal?> ActualHours { get; set; }
		public Optional<decimal?> EstimatedParts { get; set; }
		public Optional<decimal?> EstimatedLabor { get; set; }
		public Optional<decimal?> ActualParts { get; set; }
		public Optional<decimal?> ActualLabor { get; set; }
		public Optional<string?> Description { get; set; }
		public Optional<List<short>?> SymptomIds { get; set; }
		public Optional<string?> DtcCodes { get; set; }
		public Optional<string?> CompletionNotes { get; set; }
		public Optional<double?> MeterMeters { get; set; }
		public Optional<double?> MeterEngineSeconds { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => WorkOrderRules.Validate(this);
	}

	/// <summary>One line of the CSV file, as text.</summary>
	public class WorkOrderImportRowDto
	{
		/// <summary>The line number in the file, for the answer.</summary>
		public int Line { get; set; }
		public string? Asset { get; set; }
		public string? Title { get; set; }
		public string? Priority { get; set; }
		public string? Category { get; set; }
		public string? DueDate { get; set; }
		public string? AssignedTo { get; set; }
		public string? Notes { get; set; }
	}

	public class WorkOrderImportDto : IValidatableObject
	{
		public List<WorkOrderImportRowDto?>? Rows { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (Rows == null || Rows.Count == 0) yield return new ValidationResult("The file has no rows.", ["Rows"]);
			else if (Rows.Count > db_model.FleetManagement.WorkOrderLimits.ImportRows) yield return new ValidationResult($"At most {db_model.FleetManagement.WorkOrderLimits.ImportRows} rows can be imported at once.", ["Rows"]);
			else if (Rows.Any(r => r == null)) yield return new ValidationResult("A row cannot be empty.", ["Rows"]);
		}
	}

	public class WorkOrderImportSkipDto
	{
		public int Line { get; set; }
		public required string Reason { get; set; }
	}

	public class WorkOrderImportResultDto
	{
		public int Added { get; set; }
		public required List<WorkOrderImportSkipDto> Skipped { get; set; }
	}
}
