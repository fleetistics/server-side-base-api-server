using api_server.Controllers.Contacts.Dto;

namespace api_server.ContactsDashboard
{
	public class ContactsDashboardSummaryDto
	{
		public required int Companies { get; set; }
		public required int ActiveAccounts { get; set; }
		/// <summary>Companies with any status but Active.</summary>
		public required int InactiveAccounts { get; set; }
		/// <summary>Contact people who are not archived.</summary>
		public required int Contacts { get; set; }
		public required int Employees { get; set; }
		/// <summary>Completed activities.</summary>
		public required int Logged { get; set; }
		/// <summary>Scheduled activities that have not started.</summary>
		public required int Upcoming { get; set; }
		/// <summary>Scheduled activities whose start time has passed.</summary>
		public required int Overdue { get; set; }
		public required List<ContactsDashboardTypeDto> LoggedByType { get; set; }
	}

	public class ContactsDashboardTypeDto
	{
		public required short TypeId { get; set; }
		public required string Name { get; set; }
		public required int Count { get; set; }
	}

	public class ContactsDashboardCompaniesDto
	{
		/// <summary>By logged and scheduled activities.</summary>
		public required List<ContactsDashboardBarDto> ByActivity { get; set; }
		public required List<ContactsDashboardBarDto> ByContacts { get; set; }
	}

	public class ContactsDashboardBarDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		public required int Value { get; set; }
	}

	public class ContactsDashboardEmployeesDto
	{
		public required List<ContactsDashboardEmployeeDto> Employees { get; set; }
		/// <summary>Logged activities of people who are no longer members of the company.</summary>
		public required int FormerMemberLogged { get; set; }
	}

	public class ContactsDashboardEmployeeDto
	{
		public required int UserId { get; set; }
		public required string Name { get; set; }
		/// <summary>All logged activities.</summary>
		public required int Total { get; set; }
		public required int Calls { get; set; }
		public required int Meetings { get; set; }
		public required int Emails { get; set; }
		public required int SiteVisits { get; set; }
		public required int Upcoming { get; set; }
		public int? LastActivityId { get; set; }
		public string? LastActivitySubject { get; set; }
		public DateTime? LastActivityDate { get; set; }
	}

	public class ContactsDashboardActivitiesDto
	{
		public required List<ActivityDto> Activities { get; set; }
		/// <summary>How many the chosen list has.</summary>
		public required int Total { get; set; }
		public required int Logged { get; set; }
		public required int Upcoming { get; set; }
		public required int Overdue { get; set; }
		public DateTime? LastLoggedDate { get; set; }
		/// <summary>The company's contact people who are not archived; only when a company was asked for.</summary>
		public int? CompanyContacts { get; set; }
	}

	public class ContactsDashboardAccountsDto
	{
		public required List<ContactsDashboardAccountDto> Accounts { get; set; }
		public required int Total { get; set; }
	}

	public class ContactsDashboardAccountDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		public required int Contacts { get; set; }
		public required int Logged { get; set; }
	}
}
