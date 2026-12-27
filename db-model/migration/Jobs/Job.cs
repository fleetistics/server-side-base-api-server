namespace db_model.Jobs
{
	public static class JobKind
	{
		public const short Customer = 1;
		/// <summary>Work for the company itself: the contact belongs to it.</summary>
		public const short CompanyTask = 2;
	}

	public static class JobStep
	{
		public const short Request = 1;
		public const short Quoted = 2;
		public const short Approved = 3;
		public const short Scheduled = 4;
		public const short Dispatched = 5;
		public const short EnRoute = 6;
		public const short OnSite = 7;
		public const short Completed = 8;
		public const short Invoiced = 9;
		public const short Paid = 10;
		public const short Closed = 11;
		public const short OnHold = 12;
		public const short ReturnVisit = 13;
		public const short Cancelled = 14;
	}

	public static class JobRequestSource
	{
		public const short Portal = 1;
	}

	public static class JobRequestEventType
	{
		public const short Created = 1;
		public const short Edited = 2;
		public const short AssessmentScheduled = 3;
		public const short AssessmentRescheduled = 4;
		public const short AssessmentDone = 5;
		public const short Archived = 6;
		public const short Unarchived = 7;
		public const short Deleted = 8;
		public const short Converted = 9;
	}

	public static class JobEventType
	{
		public const short Created = 1;
		public const short Edited = 2;
		public const short Step = 3;
	}

	/// <summary>What the counter numbers.</summary>
	public static class JobCounterKind
	{
		public const short Request = 1;
		public const short Job = 2;
	}

	public static class JobLimits
	{
		public const int FirstNumber = 1001;
		public const int Title = 200;
		public const int Name = 200;
		public const int SiteLabel = 200;
		public const int Street = 200;
		public const int City = 100;
		public const int State = 50;
		public const int Zip = 20;
		public const int Item = 200;
		public const int Notes = 4000;
		public const int Findings = 2000;
		public const int Scope = 8000;
		public const int Note = 500;
		public const int Lines = 100;
		public const int LineText = 200;
		public const int DefaultMinutes = 60;
		public const int MaxMinutes = 60_000;
		public const decimal Quantity = 1_000_000m;
		public const decimal Money = 9_999_999_999.99m;
		public const decimal Total = 9_999_999_999_999.99m;
	}

	/// <summary>Work someone asked for. Phone and email of the contact are never copied.</summary>
	public class JobRequest
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int Number { get; set; }
		public string Title { get; set; } = default!;
		public int ContactUserId { get; set; }
		public string ContactName { get; set; } = default!;
		public int? ContactCompanyId { get; set; }
		public string? CompanyName { get; set; }
		public string? SiteLabel { get; set; }
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
		public string? Item { get; set; }
		public string? Notes { get; set; }
		public short SourceId { get; set; }
		public DateOnly ReceivedDate { get; set; }
		public DateOnly? AssessmentDate { get; set; }
		public TimeOnly? AssessmentTime { get; set; }
		public int? AssessmentUserId { get; set; }
		public bool AssessmentDone { get; set; }
		public DateOnly? AssessmentDoneDate { get; set; }
		public string? Findings { get; set; }
		public bool IsArchived { get; set; }
		/// <summary>Hidden from every read. The row stays.</summary>
		public bool IsDeleted { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>Raised by every step, so that a step taken on an old view is refused.</summary>
		public int Version { get; set; }
	}

	public class JobRequestEvent
	{
		public int Id { get; set; }
		public int RequestId { get; set; }
		public short TypeId { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
		public string? Note { get; set; }
	}

	public class Job
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int Number { get; set; }
		public short KindId { get; set; }
		public short StepId { get; set; }
		/// <summary>The step a job on hold, waiting for a return visit or cancelled was on.</summary>
		public short? HeldFromStepId { get; set; }
		/// <summary>The reason or note of that side step.</summary>
		public string? HoldReason { get; set; }
		public string Title { get; set; } = default!;
		public int ContactUserId { get; set; }
		public string ContactName { get; set; } = default!;
		public int? ContactCompanyId { get; set; }
		public string? CompanyName { get; set; }
		public string? SiteLabel { get; set; }
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
		public string? Item { get; set; }
		public int? AssetId { get; set; }
		public string? Scope { get; set; }
		public int? AssigneeUserId { get; set; }
		/// <summary>Day and time as planned, in the company's time zone.</summary>
		public DateOnly? PlannedDate { get; set; }
		public TimeOnly? PlannedTime { get; set; }
		public int DurationMinutes { get; set; }
		public decimal Total { get; set; }
		public int? RequestId { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public int Version { get; set; }
	}

	public class JobLine
	{
		public int Id { get; set; }
		public int JobId { get; set; }
		public int Position { get; set; }
		public string Text { get; set; } = default!;
		public decimal Quantity { get; set; }
		public decimal Rate { get; set; }
		public decimal Amount { get; set; }
	}

	public class JobEvent
	{
		public int Id { get; set; }
		public int JobId { get; set; }
		public short TypeId { get; set; }
		public short? FromStepId { get; set; }
		public short? ToStepId { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
		public string? Note { get; set; }
	}

	/// <summary>The last number given out, per company and kind.</summary>
	public class JobCounter
	{
		public int CompanyId { get; set; }
		public short Kind { get; set; }
		public int LastNumber { get; set; }
	}
}
