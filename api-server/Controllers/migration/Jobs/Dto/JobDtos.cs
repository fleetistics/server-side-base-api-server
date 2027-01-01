namespace api_server.Jobs
{
	public sealed class JobRequestRowDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public string Title { get; set; } = default!;
		public string ContactName { get; set; } = default!;
		public string? CompanyName { get; set; }
		public DateOnly ReceivedDate { get; set; }
		public DateOnly? AssessmentDate { get; set; }
		public TimeOnly? AssessmentTime { get; set; }
		public string? AssessorName { get; set; }
		public bool AssessmentDone { get; set; }
		/// <summary>1 new, 2 assessment scheduled, 3 overdue, 4 assessed, 5 converted, 6 archived.</summary>
		public short StatusId { get; set; }
		public int? JobId { get; set; }
		public int? JobNumber { get; set; }
		/// <summary>The newest quote of the request.</summary>
		public int? QuoteId { get; set; }
		public string? QuoteNumber { get; set; }
	}

	public sealed class JobRequestPageDto
	{
		public required List<JobRequestRowDto> Items { get; set; }
		public int Total { get; set; }
		/// <summary>Every request of the company, without the filter and search.</summary>
		public int All { get; set; }
	}

	public sealed class JobRequestSummaryDto
	{
		public int Open { get; set; }
		public int New { get; set; }
		public int Scheduled { get; set; }
		public int Overdue { get; set; }
		public int Assessed { get; set; }
		public int Converted { get; set; }
		public int Archived { get; set; }
	}

	public sealed class JobHistoryDto
	{
		/// <summary>Requests: 1 created, 2 edited, 3 assessment scheduled, 4 rescheduled, 5 done, 6 archived, 7 unarchived, 8 deleted, 9 converted. Jobs: 1 created, 2 edited, 3 step.</summary>
		public short TypeId { get; set; }
		public short? FromStepId { get; set; }
		public short? ToStepId { get; set; }
		public DateTime Date { get; set; }
		public string? By { get; set; }
		public string? Note { get; set; }
	}

	/// <summary>The contact of a request or a job: names as copied, phone and email as they are now and only when the user may see the contact.</summary>
	public class JobContactFactsDto
	{
		public int ContactUserId { get; set; }
		public string ContactName { get; set; } = default!;
		public string? CompanyName { get; set; }
		public string? Phone { get; set; }
		public string? Email { get; set; }
		public string? SiteLabel { get; set; }
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
		public string? Item { get; set; }
	}

	public sealed class JobRequestDto : JobContactFactsDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public string Title { get; set; } = default!;
		/// <summary>1 customer, 2 company task.</summary>
		public short KindId { get; set; }
		public string? Notes { get; set; }
		public short SourceId { get; set; }
		public DateOnly ReceivedDate { get; set; }
		public DateOnly? AssessmentDate { get; set; }
		public TimeOnly? AssessmentTime { get; set; }
		public int? AssessmentUserId { get; set; }
		public string? AssessorName { get; set; }
		public bool AssessmentDone { get; set; }
		public DateOnly? AssessmentDoneDate { get; set; }
		public string? Findings { get; set; }
		public short StatusId { get; set; }
		public int? JobId { get; set; }
		public int? JobNumber { get; set; }
		public int? QuoteId { get; set; }
		public string? QuoteNumber { get; set; }
		public int Version { get; set; }
		public required List<JobHistoryDto> History { get; set; }
	}

	public sealed class JobSiteDto
	{
		public string? Label { get; set; }
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
	}

	public class SaveJobRequestDto
	{
		public string? Title { get; set; }
		public int ContactUserId { get; set; }
		public JobSiteDto? Site { get; set; }
		public string? Item { get; set; }
		public string? Notes { get; set; }
	}

	public sealed class UpdateJobRequestDto : SaveJobRequestDto
	{
		public int Version { get; set; }
	}

	public sealed class CreatedJobRecordDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
	}

	public sealed class JobRequestStepDto
	{
		public int Version { get; set; }
	}

	public sealed class ScheduleAssessmentDto
	{
		public int Version { get; set; }
		public DateOnly? Date { get; set; }
		public TimeOnly? Time { get; set; }
		public int? UserId { get; set; }
	}

	public sealed class AssessmentDoneDto
	{
		public int Version { get; set; }
		public string? Findings { get; set; }
	}

	public sealed class ConvertJobRequestDto
	{
		public int Version { get; set; }
		/// <summary>Required for a company task only.</summary>
		public DateOnly? PlannedDate { get; set; }
		public TimeOnly? PlannedTime { get; set; }
		public int? AssigneeUserId { get; set; }
	}

	public sealed class JobContactDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
		public string? CompanyName { get; set; }
		/// <summary>1 customer, 2 company task.</summary>
		public short KindId { get; set; }
	}

	public sealed class JobPersonDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
	}

	public sealed class JobLineDto
	{
		public string? Text { get; set; }
		public decimal Quantity { get; set; }
		public decimal Rate { get; set; }
		/// <summary>Worked out by the server; ignored in a request.</summary>
		public decimal Amount { get; set; }
	}

	public sealed class JobInvoiceLinkDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		/// <summary>1 Draft, 8 Issued, 9 Void, 10 Closed.</summary>
		public short StatusId { get; set; }
		/// <summary>What is still owed; 0 for a draft and a void invoice.</summary>
		public decimal Balance { get; set; }
	}

	public sealed class JobDto : JobContactFactsDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public short KindId { get; set; }
		public short StepId { get; set; }
		public short? HeldFromStepId { get; set; }
		public string? HoldReason { get; set; }
		public string Title { get; set; } = default!;
		public int? AssetId { get; set; }
		public string? AssetCode { get; set; }
		public string? Scope { get; set; }
		public int? AssigneeUserId { get; set; }
		public string? AssigneeName { get; set; }
		public DateOnly? PlannedDate { get; set; }
		public TimeOnly? PlannedTime { get; set; }
		public int DurationMinutes { get; set; }
		public decimal Total { get; set; }
		public int? RequestId { get; set; }
		public int? RequestNumber { get; set; }
		public int Version { get; set; }
		public required List<JobLineDto> Lines { get; set; }
		public required List<JobHistoryDto> History { get; set; }
		public required List<JobQuoteLinkDto> Quotes { get; set; }
		/// <summary>Newest first, void invoices included.</summary>
		public required List<JobInvoiceLinkDto> Invoices { get; set; }
		/// <summary>A completed, invoiced or paid customer job.</summary>
		public bool CanInvoice { get; set; }
		/// <summary>The job is a work order: from Approved on.</summary>
		public bool HasWorkOrder { get; set; }
		/// <summary>The steps the job can be moved to by hand now.</summary>
		public required List<short> AllowedSteps { get; set; }
		/// <summary>False when closed or cancelled.</summary>
		public bool CanEdit { get; set; }
	}

	public sealed class SetJobAssetDto
	{
		public int Version { get; set; }
		public int AssetId { get; set; }
	}

	public sealed class UpdateJobDto
	{
		public int Version { get; set; }
		public string? Title { get; set; }
		public int ContactUserId { get; set; }
		public JobSiteDto? Site { get; set; }
		public string? Item { get; set; }
		public int? AssetId { get; set; }
		public string? Scope { get; set; }
		public int? AssigneeUserId { get; set; }
		public DateOnly? PlannedDate { get; set; }
		public TimeOnly? PlannedTime { get; set; }
		public int DurationMinutes { get; set; } = 60;
		public List<JobLineDto>? Lines { get; set; }
	}

	public sealed class MoveJobDto
	{
		public int Version { get; set; }
		public short StepId { get; set; }
		/// <summary>The reason of a hold (required); an optional note otherwise.</summary>
		public string? Note { get; set; }
		/// <summary>With a move to Scheduled, Dispatched, En route or On site; what is left out stays as it is.</summary>
		public DateOnly? PlannedDate { get; set; }
		public TimeOnly? PlannedTime { get; set; }
		public int? AssigneeUserId { get; set; }
	}
}
