namespace api_server.ScheduledReports
{
	public class ScheduledReportOptionsDto
	{
		public required List<ScheduledReportKindDto> Reports { get; set; }
		/// <summary>The company's time zone: schedule times are in it.</summary>
		public required string TimeZone { get; set; }
	}

	public class ScheduledReportKindDto
	{
		public short Id { get; set; }
		public required string Name { get; set; }
		/// <summary>Empty when the report is the state at the time of the run.</summary>
		public required List<ScheduledReportPeriodDto> Periods { get; set; }
	}

	public class ScheduledReportPeriodDto
	{
		public short Id { get; set; }
		public required string Name { get; set; }
	}

	public class ReportMemberDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public bool HasEmail { get; set; }
	}

	public class ScheduledReportSummaryDto
	{
		public int Total { get; set; }
		public int Active { get; set; }
		public int DueIn7Days { get; set; }
		/// <summary>Different people over all schedules.</summary>
		public int Recipients { get; set; }
	}

	public class ReportScheduleDto
	{
		public int Id { get; set; }
		public short ReportId { get; set; }
		public required string ReportName { get; set; }
		/// <summary>1 once, 2 daily, 3 weekly, 4 monthly.</summary>
		public short CadenceId { get; set; }
		/// <summary>0 Sunday to 6 Saturday.</summary>
		public short? Weekday { get; set; }
		public short? MonthDay { get; set; }
		public DateOnly? StartDate { get; set; }
		/// <summary>"HH:mm" in the company's time zone.</summary>
		public required string Time { get; set; }
		public required string TimeZone { get; set; }
		public short? PeriodId { get; set; }
		public DateTime? NextRun { get; set; }
		/// <summary>1 active, 2 paused, 3 completed.</summary>
		public short StatusId { get; set; }
		/// <summary>1 by a person, 2 the responsible person left, 3 the company is archived.</summary>
		public short? PauseReasonId { get; set; }
		public required List<ReportScheduleRecipientDto> Recipients { get; set; }
		public ReportRunRowDto? LastRun { get; set; }
		public int Version { get; set; }
	}

	public class ReportScheduleRecipientDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		/// <summary>False for someone who has left: they get nothing and have to be removed before the schedule can be saved.</summary>
		public bool IsMember { get; set; }
	}

	public class ReportSchedulePageDto
	{
		public required List<ReportScheduleDto> Schedules { get; set; }
		/// <summary>Matching the search.</summary>
		public int Total { get; set; }
		/// <summary>All of the company.</summary>
		public int All { get; set; }
	}

	public class ReportScheduleSaveDto
	{
		public short ReportId { get; set; }
		public short CadenceId { get; set; }
		public short? Weekday { get; set; }
		public short? MonthDay { get; set; }
		/// <summary>Required for a one-time schedule; the first day of a daily one.</summary>
		public DateOnly? StartDate { get; set; }
		public string? Time { get; set; }
		public short? PeriodId { get; set; }
		public int[]? RecipientIds { get; set; }
		/// <summary>As loaded; not used when creating.</summary>
		public int Version { get; set; }
	}

	public class ReportScheduleResumeDto
	{
		/// <summary>A new day, for a one-time schedule whose time has passed.</summary>
		public DateOnly? StartDate { get; set; }
	}

	public class ReportRunRowDto
	{
		public int Id { get; set; }
		public int ScheduleId { get; set; }
		public required string ReportName { get; set; }
		public required string Frequency { get; set; }
		public DateTime PlannedTime { get; set; }
		/// <summary>When the file was made, or the run gave up.</summary>
		public DateTime? FinishedDate { get; set; }
		public bool IsManual { get; set; }
		public string? RequestedBy { get; set; }
		public short? PeriodId { get; set; }
		public DateOnly? FromDate { get; set; }
		public DateOnly? ToDate { get; set; }
		public required string TimeZone { get; set; }
		/// <summary>1 waiting for the file, 2 sending, 3 done, 4 failed, 5 cancelled.</summary>
		public short StatusId { get; set; }
		public int? RowCount { get; set; }
		public long? SizeBytes { get; set; }
		public string? Problem { get; set; }
		public bool HasFile { get; set; }
		public int People { get; set; }
		public int Sent { get; set; }
		public int Failed { get; set; }
	}

	public class ReportRunDto : ReportRunRowDto
	{
		public required List<ReportRunRecipientDto> Recipients { get; set; }
	}

	public class ReportRunRecipientDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		/// <summary>1 waiting, 2 sending, 3 accepted, 4 sent, 5 failed, 6 not sent.</summary>
		public short EmailStatusId { get; set; }
		public string? Problem { get; set; }
		public DateTime? EmailDate { get; set; }
	}

	public class ReportRunPageDto
	{
		public required List<ReportRunRowDto> Runs { get; set; }
		public int Total { get; set; }
	}
}
