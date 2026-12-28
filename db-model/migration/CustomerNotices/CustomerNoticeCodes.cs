namespace db_model.CustomerNotices
{
	/// <summary>Where a notification of one person comes from.</summary>
	public static class UserNotificationKind
	{
		public const short CustomerNotice = 1;
		/// <summary>An event of the company (AID-113); the source is a company_notice row.</summary>
		public const short Event = 2;
		public const short Max = 2;
	}

	public static class NoticeSeverity
	{
		public const short Info = 1;
		public const short Warning = 2;
		public const short Critical = 3;
		public const short Max = 3;
	}

	public static class NoticeEmailStatus
	{
		public const short NotByEmail = 1;
		public const short Waiting = 2;
		/// <summary>In the outbox, not yet taken by the email service.</summary>
		public const short Sending = 3;
		public const short Accepted = 4;
		public const short Sent = 5;
		public const short Failed = 6;
		public const short Canceled = 7;
		public const short Max = 7;
	}

	public static class CustomerNoticeLimits
	{
		public const int Title = 200;
		public const int Body = 5000;
		public const int TemplateName = 100;
		public const int Companies = 500;
		public const int Url = 500;
		public const int Problem = 200;
		public const int EmailRef = 64;
		public const int PageSize = 20;
		public const int RecipientPageSize = 50;
	}
}
