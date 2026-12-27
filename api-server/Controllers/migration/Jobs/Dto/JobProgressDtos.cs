namespace api_server.Jobs
{
	/// <summary>
	/// One job of the day. The times are minutes of the company's wall clock from midnight of the day; they are below 0 or above 1440 when a time is on
	/// another day.
	/// </summary>
	public class JobProgressRowDto
	{
		public required int Id { get; set; }
		public required int Number { get; set; }
		public required short KindId { get; set; }
		public required short StepId { get; set; }
		public required string Title { get; set; }
		public required string ContactName { get; set; }
		public string? CompanyName { get; set; }
		/// <summary>The item worked on, else the asset's code.</summary>
		public string? Item { get; set; }
		public int? AssigneeUserId { get; set; }
		public string? AssigneeName { get; set; }
		public required string Status { get; set; }
		/// <summary>green, amber, red or slate.</summary>
		public required string Tone { get; set; }
		/// <summary>waiting, active, done or none.</summary>
		public required string Phase { get; set; }
		public int? VarianceMinutes { get; set; }
		public int? PlannedStart { get; set; }
		public int? PlannedEnd { get; set; }
		public int? ActualStart { get; set; }
		public int? ActualEnd { get; set; }
		/// <summary>Of a job on site with a planned time.</summary>
		public int? ExpectedEnd { get; set; }
	}

	public class JobProgressDto
	{
		public required DateOnly Date { get; set; }
		public required DateOnly Today { get; set; }
		/// <summary>The minute of the day, only when the day is today.</summary>
		public int? NowMinute { get; set; }
		public required List<JobProgressRowDto> Jobs { get; set; }
	}
}
