using api_server.Notifications;

namespace api_server.SupportCases
{
	// What a customer gets. No property here comes from support_case_internal or support_case_note, and none may be added:
	// the staff side (AID-98) needs DTOs of its own. No user Id, staff email or staff phone is given either.

	public sealed class SupportCaseRowDto
	{
		public int Number { get; set; }
		public required string Title { get; set; }
		public string? Description { get; set; }
		public short CategoryId { get; set; }
		public short PriorityId { get; set; }
		public short StatusId { get; set; }
		public string? CreatedBy { get; set; }
		public string? AssignedTo { get; set; }
		public DateTime LastActivityDate { get; set; }
		public int MessageCount { get; set; }
	}

	public sealed class SupportCasePageDto
	{
		public required List<SupportCaseRowDto> Cases { get; set; }
		public int Total { get; set; }
	}

	/// <summary>Of the whole company; the filters do not change them.</summary>
	public sealed class SupportCaseSummaryDto
	{
		public int Open { get; set; }
		public int InProgress { get; set; }
		public int Resolved { get; set; }
		public int Urgent { get; set; }
	}

	/// <summary>What the new case window is filled with.</summary>
	public sealed class SupportCaseDefaultsDto
	{
		public required string CompanyName { get; set; }
		public string? ContactName { get; set; }
		public string? Email { get; set; }
		public string? Phone { get; set; }
		public required string TimeZone { get; set; }
	}

	public sealed class SupportCaseDto
	{
		public int Number { get; set; }
		public required string CompanyName { get; set; }
		public required string Title { get; set; }
		public string? Description { get; set; }
		public short CategoryId { get; set; }
		public short PriorityId { get; set; }
		public short StatusId { get; set; }
		public required string ContactName { get; set; }
		public required string Email { get; set; }
		public string? CcEmail { get; set; }
		public required string Phone { get; set; }
		public short BestTimeId { get; set; }
		public required string TimeZone { get; set; }
		public string? Remark { get; set; }
		public string? CreatedBy { get; set; }
		public string? AssignedTo { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LastActivityDate { get; set; }
		public required List<SupportCaseMessageDto> Messages { get; set; }
		public required List<SupportCaseFileDto> Files { get; set; }
		public required List<SupportCaseChangeDto> Changes { get; set; }
		/// <summary>Absent while the case has none.</summary>
		public CaseReminderDto? Reminder { get; set; }
	}

	public sealed class SupportCaseMessageDto
	{
		public int Id { get; set; }
		public required string Body { get; set; }
		public bool IsFromSupport { get; set; }
		/// <summary>Not given for a message of Support.</summary>
		public string? Author { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public sealed class SupportCaseFileDto
	{
		public int Id { get; set; }
		public short KindId { get; set; }
		public required string Name { get; set; }
		public required string ContentType { get; set; }
		public long SizeBytes { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public sealed class SupportCaseChangeDto
	{
		public int Id { get; set; }
		public short KindId { get; set; }
		public short? FromId { get; set; }
		public short? ToId { get; set; }
		public string? FromUser { get; set; }
		public string? ToUser { get; set; }
		public string? Reason { get; set; }
		/// <summary>True when the change was made by someone outside the company; By is not given then.</summary>
		public bool IsFromSupport { get; set; }
		public string? By { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public class SupportCaseCreateDto
	{
		public string? ContactName { get; set; }
		public string? Email { get; set; }
		public string? CcEmail { get; set; }
		public string? Phone { get; set; }
		public short? BestTimeId { get; set; }
		public string? TimeZone { get; set; }
		public string? Remark { get; set; }
		public string? Title { get; set; }
		public string? Description { get; set; }
		public short? CategoryId { get; set; }
		/// <summary>The same for every retry of one new case.</summary>
		public Guid RequestKey { get; set; }
		/// <summary>Stored with the case.</summary>
		public CaseReminderSaveDto? Reminder { get; set; }
		/// <summary>The Ask Bart entry the case was opened from. It is linked when it is the caller's own, of this company and has no case yet; else it is ignored.</summary>
		public long? AiBartEntryId { get; set; }
	}

	public sealed class SupportCaseMessageCreateDto
	{
		public string? Body { get; set; }
		public Guid RequestKey { get; set; }
	}

	public sealed class SupportCaseStatusDto
	{
		/// <summary>The status the user saw.</summary>
		public short SeenStatusId { get; set; }
		/// <summary>Required to reopen.</summary>
		public string? Reason { get; set; }
	}
}
