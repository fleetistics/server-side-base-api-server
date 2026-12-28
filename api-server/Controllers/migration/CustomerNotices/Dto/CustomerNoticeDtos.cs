namespace api_server.CustomerNotices
{
	public class NoticeCompanyDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
	}

	public class NoticeRoleDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
	}

	public class NoticeAudienceRequestDto
	{
		public bool AllCompanies { get; set; }
		public int[]? CompanyIds { get; set; }
		/// <summary>Empty: all roles.</summary>
		public int[]? RoleIds { get; set; }
	}

	public class NoticeAudienceDto
	{
		public int Companies { get; set; }
		public int People { get; set; }
		/// <summary>People with an email address that can be used.</summary>
		public int WithEmail { get; set; }
	}

	public class CustomerNoticeCreateDto : NoticeAudienceRequestDto
	{
		public string? Title { get; set; }
		public string? Body { get; set; }
		public short SeverityId { get; set; }
		public string? TemplateName { get; set; }
		public bool InBell { get; set; }
		public bool InWindow { get; set; }
		public bool ByEmail { get; set; }
		/// <summary>The last day it shows, in the company time zone of the sender. Empty: until it is lifted.</summary>
		public DateOnly? EndDate { get; set; }
		public Guid RequestKey { get; set; }
		/// <summary>The counts the user confirmed.</summary>
		public int CompanyCount { get; set; }
		public int PeopleCount { get; set; }
	}

	public class CustomerNoticeRowDto
	{
		public int Id { get; set; }
		public required string Title { get; set; }
		public short SeverityId { get; set; }
		public string? TemplateName { get; set; }
		public bool AllCompanies { get; set; }
		/// <summary>Given when one company was chosen.</summary>
		public string? CompanyName { get; set; }
		public int CompanyCount { get; set; }
		public int PeopleCount { get; set; }
		public required List<string> RoleNames { get; set; }
		public bool InBell { get; set; }
		public bool InWindow { get; set; }
		public bool ByEmail { get; set; }
		public int EmailSent { get; set; }
		public int EmailFailed { get; set; }
		/// <summary>Waiting, sending or accepted.</summary>
		public int EmailOpen { get; set; }
		/// <summary>1 active, 2 ended, 3 lifted.</summary>
		public short StatusId { get; set; }
		public DateTime? EndDate { get; set; }
		public DateTime? LiftedDate { get; set; }
		public string? LiftedBy { get; set; }
		public string? SentBy { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public class CustomerNoticePageDto
	{
		public required List<CustomerNoticeRowDto> Notices { get; set; }
		public int Total { get; set; }
	}

	public class CustomerNoticeDto : CustomerNoticeRowDto
	{
		/// <summary>Title and text as the first recipient sees them.</summary>
		public required string ShownTitle { get; set; }
		public required string ShownBody { get; set; }
		public string? ShownName { get; set; }
		public string? ShownCompany { get; set; }
		public required List<string> CompanyNames { get; set; }
	}

	public class CustomerNoticeRecipientDto
	{
		public int Id { get; set; }
		public required string CompanyName { get; set; }
		public required string Name { get; set; }
		public short EmailStatusId { get; set; }
		public string? Problem { get; set; }
		public DateTime? ReadDate { get; set; }
		public DateTime? DismissedDate { get; set; }
	}

	public class CustomerNoticeRecipientPageDto
	{
		public required List<CustomerNoticeRecipientDto> People { get; set; }
		public int Total { get; set; }
	}

	public class CustomerNoticeSummaryDto
	{
		public int Sent { get; set; }
		public int ActiveWindows { get; set; }
	}

	public class CustomerNoticeTemplateDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public short SeverityId { get; set; }
		public required string Title { get; set; }
		public required string Body { get; set; }
		public bool InBell { get; set; }
		public bool InWindow { get; set; }
		public bool ByEmail { get; set; }
		/// <summary>Part of the program: cannot be changed or deleted.</summary>
		public bool BuiltIn { get; set; }
		public int Version { get; set; }
	}

	public class CustomerNoticeTemplateSaveDto
	{
		public string? Name { get; set; }
		public short SeverityId { get; set; }
		public string? Title { get; set; }
		public string? Body { get; set; }
		public bool InBell { get; set; }
		public bool InWindow { get; set; }
		public bool ByEmail { get; set; }
		/// <summary>The version that was changed; not used for a new template.</summary>
		public int Version { get; set; }
	}
}
