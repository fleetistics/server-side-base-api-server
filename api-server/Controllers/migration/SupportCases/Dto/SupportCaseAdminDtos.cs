using api_server.Notifications;

namespace api_server.SupportCases
{
	// What the staff get. These hold internal data: no customer endpoint may use them.

	public sealed class SupportCaseAdminRowDto
	{
		public int Number { get; set; }
		public required string CompanyName { get; set; }
		public required string Title { get; set; }
		public short CategoryId { get; set; }
		public short PriorityId { get; set; }
		public short StatusId { get; set; }
		public string? AssignedTo { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public sealed class SupportCaseAdminPageDto
	{
		public required List<SupportCaseAdminRowDto> Cases { get; set; }
		public int Total { get; set; }
	}

	public sealed class SupportCaseAdminSummaryDto
	{
		public int Open { get; set; }
		public int Waiting { get; set; }
		/// <summary>Waiting for support for more than 3 days.</summary>
		public int Overdue { get; set; }
		public int Unassigned { get; set; }
	}

	public sealed class SupportCaseExportDto
	{
		public required string FileName { get; set; }
		public required string Csv { get; set; }
		/// <summary>Rows in the file.</summary>
		public int Rows { get; set; }
		/// <summary>Rows the filters match; more than Rows when the file is cut off.</summary>
		public int Total { get; set; }
	}

	public sealed class SupportCaseCompanyDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
	}

	public sealed class SupportCaseContactDto
	{
		public required string Name { get; set; }
		public string? Email { get; set; }
		public string? Phone { get; set; }
	}

	public sealed class SupportCaseContactsDto
	{
		/// <summary>The company's time zone.</summary>
		public required string TimeZone { get; set; }
		public required List<SupportCaseContactDto> Contacts { get; set; }
	}

	public sealed class SupportCaseStaffDto
	{
		public int UserId { get; set; }
		public required string Name { get; set; }
		/// <summary>The caller, for "Assign to me".</summary>
		public bool IsMe { get; set; }
	}

	public sealed class SupportCaseAdminMessageDto
	{
		public int Id { get; set; }
		public required string Body { get; set; }
		public bool IsFromSupport { get; set; }
		public string? Author { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public sealed class SupportCaseNoteDto
	{
		public int Id { get; set; }
		public required string Body { get; set; }
		public string? Author { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public sealed class SupportCaseAdminDto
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
		public int? AssignedToUserId { get; set; }
		public string? AssignedTo { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LastActivityDate { get; set; }
		public short? DepartmentId { get; set; }
		public short? TypeId { get; set; }
		public short? NextStepId { get; set; }
		public short? ColorTagId { get; set; }
		public string? ManufacturerCase { get; set; }
		public string? ShippingTicket { get; set; }
		public string? Installer { get; set; }
		public string? Memo { get; set; }
		/// <summary>Of the internal fields; absent while none were saved.</summary>
		public string? InternalVersion { get; set; }
		public required List<SupportCaseAdminMessageDto> Messages { get; set; }
		public required List<SupportCaseFileDto> Files { get; set; }
		/// <summary>By is always the person's name here; IsFromSupport marks someone outside the company.</summary>
		public required List<SupportCaseChangeDto> Changes { get; set; }
		public required List<SupportCaseNoteDto> Notes { get; set; }
		/// <summary>Absent while the case has none.</summary>
		public CaseReminderDto? Reminder { get; set; }
	}

	public sealed class SupportCaseSaveDto
	{
		public int? AssignedToUserId { get; set; }
		public short PriorityId { get; set; }
		public short StatusId { get; set; }
		public short? DepartmentId { get; set; }
		public short? TypeId { get; set; }
		public short? NextStepId { get; set; }
		public short? ColorTagId { get; set; }
		public string? ManufacturerCase { get; set; }
		public string? ShippingTicket { get; set; }
		public string? Installer { get; set; }
		public string? Memo { get; set; }
		/// <summary>What the user saw when they started.</summary>
		public short SeenStatusId { get; set; }
		public short SeenPriorityId { get; set; }
		public int? SeenAssignedToUserId { get; set; }
		public string? SeenInternalVersion { get; set; }
	}

	public sealed class SupportCaseAdminCreateDto : SupportCaseCreateDto
	{
		public int CompanyId { get; set; }
	}

	public sealed class SupportCaseNoteCreateDto
	{
		public string? Body { get; set; }
	}
}
