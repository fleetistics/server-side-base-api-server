using db_model.Assets;
using db_model.Companies;

namespace db_model.FleetManagement
{
	/// <summary>A recurring service of one company asset (Fleet ▸ Maintenance), due by time, distance or engine time. Never deleted; it can be made inactive.</summary>
	public class FleetServiceSchedule
	{
		public int Id { get; set; }

		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>Per company from 1, shown as S-1.</summary>
		public int Number { get; set; }
		public int CompanyAssetId { get; set; }
		public int CreatedByUserId { get; set; }

		public string Task { get; set; } = default!;
		/// <summary>As on orders.</summary>
		public short? CategoryId { get; set; }
		public short PriorityId { get; set; }
		public decimal? EstimatedHours { get; set; }
		public bool IsActive { get; set; }

		// The intervals; at least one is set.
		public int? TimeValue { get; set; }
		/// <summary>1 days, 2 months (<see cref="ServiceTimeUnit"/>); set exactly when TimeValue is.</summary>
		public short? TimeUnitId { get; set; }
		public double? DistanceIntervalMeters { get; set; }
		public double? EngineIntervalSeconds { get; set; }

		// The last service: the starting point of each interval.
		public DateOnly? LastServiceDate { get; set; }
		public double? LastServiceMeters { get; set; }
		public double? LastServiceEngineSeconds { get; set; }

		/// <summary>The last completion had no reading, so the old starting point stayed.</summary>
		public bool OdometerKept { get; set; }
		public bool EngineKept { get; set; }

		/// <summary>Goes up with every edit in the window and every applied service.</summary>
		public int Revision { get; set; }

		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
		public CompanyAsset? CompanyAsset { get; set; }
	}
}
