namespace api_server.DemoAccounts
{
	public class DemoAccountQuery
	{
		public string? Search { get; set; }
		/// <summary><c>active</c> (default), <c>expired</c> or <c>all</c>.</summary>
		public string? Status { get; set; }
		public int Page { get; set; } = 1;
	}

	public class DemoAccountRowDto
	{
		public int Id { get; set; }
		public string Organization { get; set; } = default!;
		public string ContactName { get; set; } = default!;
		public string? ContactEmail { get; set; }
		public string Industry { get; set; } = default!;
		public string IndustryName { get; set; } = default!;
		/// <summary><c>Creating</c>, <c>Ready</c>, <c>Ended</c> or <c>Failed</c>.</summary>
		public string State { get; set; } = default!;
		public DateOnly LastDay { get; set; }
		/// <summary>0 on the last day.</summary>
		public int DaysLeft { get; set; }
		public DateTime CreationDate { get; set; }
		public int Version { get; set; }
	}

	public class DemoAccountListDto
	{
		public List<DemoAccountRowDto> Items { get; set; } = [];
		public int TotalMatching { get; set; }
		public int PageSize { get; set; }
		public int Active { get; set; }
		public int EndingSoon { get; set; }
		public int Expired { get; set; }
	}

	public class DemoInvitationDto
	{
		public string Email { get; set; } = default!;
		public string? Name { get; set; }
		public DateTime ExpirationDate { get; set; }
		public string? JoinCode { get; set; }
	}

	public class DemoMemberDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
		public string? Email { get; set; }
		/// <summary><c>Active</c> or <c>Suspended</c>.</summary>
		public string Status { get; set; } = default!;
		/// <summary>Extend could not bring this person back: they are a member of another company and need an invitation with another address.</summary>
		public bool NeedsNewAddress { get; set; }
	}

	public class DemoHistoryDto
	{
		/// <summary><c>Created</c>, <c>Ready</c>, <c>Failed</c>, <c>Invited</c>, <c>Ended</c> or <c>Extended</c>.</summary>
		public string Type { get; set; } = default!;
		public DateTime Date { get; set; }
		/// <summary>Null when the system did it.</summary>
		public string? By { get; set; }
		public string? Note { get; set; }
	}

	public class DemoRoleDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		public bool IsDefault { get; set; }
	}

	public class DemoAccountDetailDto : DemoAccountRowDto
	{
		public string? Description { get; set; }
		public string? Place { get; set; }
		/// <summary>The sample data profile's name.</summary>
		public string SampleDataName { get; set; } = default!;
		public int FleetSize { get; set; }
		public List<string> Customers { get; set; } = [];
		public List<string> Services { get; set; } = [];
		public string? CreatedBy { get; set; }
		public DateTime? EndedDate { get; set; }
		/// <summary>What Extend adds.</summary>
		public int ExtendDays { get; set; }
		public DemoInvitationDto? Invitation { get; set; }
		public List<DemoMemberDto> Members { get; set; } = [];
		public List<DemoHistoryDto> History { get; set; } = [];
		/// <summary>The roles an invitation may give.</summary>
		public List<DemoRoleDto> Roles { get; set; } = [];
	}

	public class DemoProfileDto
	{
		public string Code { get; set; } = default!;
		public string Label { get; set; } = default!;
		public bool Government { get; set; }
		public List<string> Keywords { get; set; } = [];
		public string NamePattern { get; set; } = default!;
		public string CustomersLabel { get; set; } = default!;
		public List<string> Customers { get; set; } = [];
		public List<string> Services { get; set; } = [];
		public string Truck { get; set; } = default!;
		public string Van { get; set; } = default!;
		public string Pickup { get; set; } = default!;
		public List<string> Yards { get; set; } = [];
	}

	public class DemoAccountCreateDto
	{
		/// <summary>Made by the page, one per demo: a repeated request answers with the same demo.</summary>
		public Guid? RequestKey { get; set; }
		public string? Industry { get; set; }
		public string? Organization { get; set; }
		public string? Place { get; set; }
		public List<string>? Customers { get; set; }
		public List<string>? Services { get; set; }
		public int? FleetSize { get; set; }
		public string? ContactName { get; set; }
		public string? ContactEmail { get; set; }
		public string? Description { get; set; }
		/// <summary>A code of the industry list, optional.</summary>
		public string? Sector { get; set; }
		public string? SectorOther { get; set; }
		/// <summary>A contact of the caller's Contacts the prospect was picked from, optional.</summary>
		public int? ProspectContactId { get; set; }
		/// <summary>How long the demo is good for; the Settings length when not given.</summary>
		public int? Days { get; set; }
	}

	public class DemoSectorDto
	{
		public string Code { get; set; } = default!;
		public string Label { get; set; } = default!;
		/// <summary>The sample data profile it starts with; null where the description decides.</summary>
		public string? Profile { get; set; }
	}

	public class DemoVersionDto
	{
		public int Version { get; set; }
	}

	public class DemoInviteDto
	{
		public string? Name { get; set; }
		public string? Email { get; set; }
		public int? RoleId { get; set; }
		public int Version { get; set; }
	}

	public class DemoInviteResultDto
	{
		public DemoAccountDetailDto Demo { get; set; } = default!;
		/// <summary>As for every invitation: <c>Sent</c>, <c>Failed</c>, <c>NoTemplate</c> or <c>NotAvailable</c>.</summary>
		public string EmailState { get; set; } = default!;
		public string JoinCode { get; set; } = default!;
	}

	public class DemoSettingsDto
	{
		public int Days { get; set; }
		/// <summary>0 before the first save.</summary>
		public int Version { get; set; }
	}

	public class MyDemoDto
	{
		public bool IsDemo { get; set; }
		/// <summary>0 on the last day.</summary>
		public int DaysLeft { get; set; }
	}
}
