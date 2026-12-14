namespace db_model.CompanyManagement
{
	/// <summary>
	/// A company's target for one KPI of the fixed catalog (code, not a table). One row per KPI per company. The value is stored as entered in
	/// the chosen unit, with no conversion. Nothing reads the targets yet.
	/// </summary>
	public class KpiStandard
	{
		public int Id { get; set; }
		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>A key of the KPI catalog (validated by the service, not a reference table).</summary>
		public string KpiKey { get; set; } = default!;
		/// <summary>One of the units of that KPI in the catalog (exact text).</summary>
		public string Unit { get; set; } = default!;
		/// <summary><see cref="KpiGoal"/> id.</summary>
		public short GoalId { get; set; }
		/// <summary>The target of a number KPI, 0..1,000,000,000; null = no target yet. At most one of the two values is set.</summary>
		public double? NumberValue { get; set; }
		/// <summary>The target of the two time-of-day KPIs (Start time, End time); null = no target yet.</summary>
		public TimeOnly? TimeValue { get; set; }
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
