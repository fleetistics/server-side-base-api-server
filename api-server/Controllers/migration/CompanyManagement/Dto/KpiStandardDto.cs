namespace api_server.CompanyManagement
{
	/// <summary>One KPI standard of the caller's company. At most one of the two values is present; none means "No target set yet".</summary>
	public class KpiStandardDto
	{
		public required int Id { get; set; }
		public required string KpiKey { get; set; }
		public required string Unit { get; set; }
		/// <summary>1 At least, 2 At most, 3 Target (<c>KpiGoal</c>).</summary>
		public required short GoalId { get; set; }
		public double? NumberValue { get; set; }
		/// <summary>HH:mm; only for the two time-of-day KPIs.</summary>
		public string? TimeValue { get; set; }
	}
}
