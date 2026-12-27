namespace db_model.SupportCases
{
	public static class SupportCaseCategory
	{
		public const short Technical = 1, Billing = 2, FeatureRequest = 3, Account = 4, Hardware = 5, Training = 6, Cancellation = 7, Max = 7;
	}

	public static class SupportCasePriority
	{
		public const short Low = 1, Medium = 2, High = 3, Urgent = 4, Max = 4;
	}

	public static class SupportCaseStatus
	{
		public const short Open = 1, InProgress = 2, Waiting = 3, Resolved = 4, Closed = 5, Max = 5;
	}

	/// <summary>Best time to call: morning 8-12, afternoon 12-5, evening 5-8, anytime.</summary>
	public static class SupportCaseBestTime
	{
		public const short Morning = 1, Afternoon = 2, Evening = 3, Anytime = 4, Max = 4;
	}

	public static class SupportCaseChangeKind
	{
		public const short Created = 1, Status = 2, Assignment = 3, Priority = 4, Max = 4;
	}

	/// <summary>Staff only: green, yellow, orange, red.</summary>
	public static class SupportCaseColorTag
	{
		public const short Max = 4;
	}

	/// <summary>Staff only: customer pending response, support investigating, awaiting parts, escalated.</summary>
	public static class SupportCaseNextStep
	{
		public const short Max = 4;
	}

	/// <summary>Staff only: support, billing, sales, installation.</summary>
	public static class SupportCaseDepartment
	{
		public const short Max = 4;
	}

	/// <summary>Staff only: hardware, installation, mobile app, portal login, GPS / tracking, reporting, billing, account change, integrations, training, other.</summary>
	public static class SupportCaseType
	{
		public const short Max = 11;
	}

	public static class SupportCaseLimits
	{
		public const int Name = 200, Email = 320, Phone = 40, Remark = 500, Title = 200, Description = 5000, Body = 5000, Reason = 1000, Internal = 200, Memo = 2000;
		public const int TimeZone = 100, FileName = 200;
		public const int FirstNumber = 1001, PageSize = 20, Files = 10, FileBytes = 10 * 1024 * 1024;
	}
}
