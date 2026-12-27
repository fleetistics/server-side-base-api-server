using db_model.Assets;
using db_model.Companies;

namespace db_model.FleetManagement
{
	/// <summary>A maintenance order on one company asset (Fleet ▸ Maintenance Order). Never deleted; Archived is a status.</summary>
	public class FleetWorkOrder
	{
		public int Id { get; set; }

		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>Per company from 1001, shown as WO-1001.</summary>
		public int Number { get; set; }
		public int CompanyAssetId { get; set; }
		/// <summary>An active member when set. A user who later leaves stays.</summary>
		public int? AssigneeUserId { get; set; }
		public int CreatedByUserId { get; set; }

		public string Title { get; set; } = default!;
		public short StatusId { get; set; }
		public short PriorityId { get; set; }
		public short? SourceId { get; set; }
		public short? CategoryId { get; set; }
		public short RepairTypeId { get; set; }
		public short ServiceLocationId { get; set; }
		public string? Vendor { get; set; }
		public string? PoNumber { get; set; }

		// Calendar values in the company's time zone; never converted.
		public DateOnly? DueDate { get; set; }
		public DateOnly? ScheduledDate { get; set; }
		public TimeOnly? ScheduledTime { get; set; }

		/// <summary>A mark on the order; the asset's own status is not touched. The periods are in <see cref="FleetWorkOrderOutOfService"/>.</summary>
		public bool IsOutOfService { get; set; }
		public decimal? EstimatedHours { get; set; }
		public decimal? ActualHours { get; set; }
		public decimal? EstimatedParts { get; set; }
		public decimal? EstimatedLabor { get; set; }
		public decimal? ActualParts { get; set; }
		public decimal? ActualLabor { get; set; }

		public string? Description { get; set; }
		public short[] SymptomIds { get; set; } = [];
		public string? DtcCodes { get; set; }
		public string? CompletionNotes { get; set; }

		/// <summary>The readings at report, in metres and seconds.</summary>
		public double? MeterMeters { get; set; }
		public double? MeterEngineSeconds { get; set; }

		public DateTime CreationDate { get; set; }
		/// <summary>Set on entering Completed, kept on Archived, cleared on any other status.</summary>
		public DateTime? CompletedDate { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
		public CompanyAsset? CompanyAsset { get; set; }
	}
}
