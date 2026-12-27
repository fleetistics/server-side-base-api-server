namespace db_model.Roadside
{
	public static class RoadsideNoticeKind
	{
		public const short Created = 1;
		public const short Reminder = 2;
	}

	public static class RoadsideNoticeStatus
	{
		public const short Waiting = 1;
		/// <summary>Its emails are planned.</summary>
		public const short Handled = 2;
		/// <summary>Nothing is sent: the event was answered in time or the switch is off.</summary>
		public const short Canceled = 3;
	}

	/// <summary>One thing to tell about an event: at most one per event and kind.</summary>
	public class RoadsideNotice
	{
		public int Id { get; set; }
		public int EventId { get; set; }
		public int CompanyId { get; set; }
		public short KindId { get; set; }
		public DateTime DueDate { get; set; }
		public short StatusId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The email of a notice to one person; the fields mean what they mean for a scheduled report's recipient.</summary>
	public class RoadsideNoticeEmail
	{
		public int Id { get; set; }
		public int NoticeId { get; set; }
		public int UserId { get; set; }
		/// <summary>The values of <c>ReportEmailStatus</c>.</summary>
		public short EmailStatusId { get; set; }
		/// <summary>The reference of the latest email in the outbox.</summary>
		public string? EmailRef { get; set; }
		public DateTime? EmailDate { get; set; }
		public short Attempts { get; set; }
		public DateTime? NextAttempt { get; set; }
		public string? Problem { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
