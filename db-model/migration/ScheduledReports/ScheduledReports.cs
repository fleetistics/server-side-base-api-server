namespace db_model.ScheduledReports
{
	/// <summary>A report of a company that is made at set times and announced by email.</summary>
	public class ReportSchedule
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary><see cref="ScheduledReportKind"/></summary>
		public short ReportId { get; set; }
		/// <summary><see cref="ReportCadence"/></summary>
		public short CadenceId { get; set; }
		/// <summary>0 Sunday to 6 Saturday, for weekly.</summary>
		public short? Weekday { get; set; }
		/// <summary>1 to 28, for monthly.</summary>
		public short? MonthDay { get; set; }
		/// <summary>The day of a one-time schedule, or the first day of a daily one.</summary>
		public DateOnly? StartDate { get; set; }
		/// <summary>The clock time in the company's time zone.</summary>
		public TimeOnly LocalTime { get; set; }
		/// <summary><see cref="ReportPeriod"/>; null for a report without a period.</summary>
		public short? PeriodId { get; set; }
		/// <summary>Null unless active.</summary>
		public DateTime? NextRun { get; set; }
		/// <summary>The zone NextRun was calculated with.</summary>
		public required string ZoneId { get; set; }
		/// <summary><see cref="ReportScheduleStatus"/></summary>
		public short StatusId { get; set; }
		/// <summary><see cref="ReportPauseReason"/>; only while paused.</summary>
		public short? PauseReasonId { get; set; }
		public int CreatedByUserId { get; set; }
		/// <summary>The schedule is paused when this person leaves the company.</summary>
		public int ResponsibleUserId { get; set; }
		/// <summary>Where the portal is, for the link in the email.</summary>
		public required string PortalUrl { get; set; }
		public DateTime? DeletedDate { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>Counts the changes by people and pauses, not the runs.</summary>
		public int Version { get; set; }
	}

	public class ReportScheduleRecipient
	{
		public int ScheduleId { get; set; }
		public int UserId { get; set; }
		public int CompanyId { get; set; }
	}

	/// <summary>One run. It keeps what it needs, so that it reads right after its schedule is changed or deleted.</summary>
	public class ReportRun
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int ScheduleId { get; set; }
		public short ReportId { get; set; }
		public required string ReportName { get; set; }
		public required string Frequency { get; set; }
		public DateTime PlannedTime { get; set; }
		/// <summary>Started by hand ("Send now"); then <see cref="RequestedByUserId"/> says who.</summary>
		public bool IsManual { get; set; }
		public int? RequestedByUserId { get; set; }
		/// <summary>The organization units its content was made with; null for the whole company.</summary>
		public int[]? ReachUnitIds { get; set; }
		public short? PeriodId { get; set; }
		/// <summary>The first and last day of the data; null for a report without a period.</summary>
		public DateOnly? FromDate { get; set; }
		public DateOnly? ToDate { get; set; }
		public required string ZoneId { get; set; }
		/// <summary><see cref="ReportRunStatus"/></summary>
		public short StatusId { get; set; }
		public short Attempts { get; set; }
		public DateTime? NextAttempt { get; set; }
		/// <summary>A server is making the file until then.</summary>
		public DateTime? LeaseUntil { get; set; }
		/// <summary>In the file store; made by the server.</summary>
		public string? FileName { get; set; }
		public long? SizeBytes { get; set; }
		public int? RowCount { get; set; }
		public string? Problem { get; set; }
		public required string PortalUrl { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>When the file was made, or the run gave up.</summary>
		public DateTime? FinishedDate { get; set; }
	}

	public class ReportRunRecipient
	{
		public int Id { get; set; }
		public int RunId { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		public required string Name { get; set; }
		/// <summary><see cref="ReportEmailStatus"/></summary>
		public short EmailStatusId { get; set; }
		public short Attempts { get; set; }
		public DateTime? NextAttempt { get; set; }
		/// <summary>The reference of the latest email in the outbox.</summary>
		public string? EmailRef { get; set; }
		public DateTime? EmailDate { get; set; }
		public string? Problem { get; set; }
	}
}
