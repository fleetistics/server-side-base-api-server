using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.ContactsDashboard
{
	/// <summary>
	/// The numbers of the Contacts dashboard, for any signed-in user, always of the caller's company. Private activities, companies and people of
	/// another user are left out. Each part has its own endpoint. Errors: 400 <c>InvalidShow</c>, <c>InvalidPage</c>; 404 <c>CompanyNotFound</c>.
	/// </summary>
	public class ContactsDashboardController(IContactsDashboardService dashboard) : AuthAPIController
	{
		/// <summary>The six figures of the page and the logged activities per type.</summary>
		[HttpGet("/api/contacts/dashboard/summary")]
		[ProducesResponseType(typeof(ContactsDashboardSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetContactsDashboardSummary(CancellationToken cancellationToken) =>
			Ok(await dashboard.SummaryAsync(CompanyId, UserId, cancellationToken));

		/// <summary>The companies with the most activity and with the most contacts, eight of each.</summary>
		[HttpGet("/api/contacts/dashboard/companies")]
		[ProducesResponseType(typeof(ContactsDashboardCompaniesDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetContactsDashboardCompanies(CancellationToken cancellationToken) =>
			Ok(await dashboard.CompaniesAsync(CompanyId, UserId, cancellationToken));

		/// <summary>What every member of the company logged and has coming up.</summary>
		[HttpGet("/api/contacts/dashboard/employees")]
		[ProducesResponseType(typeof(ContactsDashboardEmployeesDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetContactsDashboardEmployees(CancellationToken cancellationToken) =>
			Ok(await dashboard.EmployeesAsync(CompanyId, UserId, cancellationToken));

		/// <summary>The activities of a company, type or employee, 50 a page. <paramref name="show"/> is logged (the default), upcoming, overdue or all.</summary>
		[HttpGet("/api/contacts/dashboard/activities")]
		[ProducesResponseType(typeof(ContactsDashboardActivitiesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetContactsDashboardActivities([FromQuery] int? companyId, [FromQuery] short? typeId, [FromQuery] int? employeeUserId,
			[FromQuery] string show = "logged", [FromQuery] int page = 1, CancellationToken cancellationToken = default)
		{
			var list = show switch
			{
				"logged" => ContactsDashboardShow.Logged,
				"upcoming" => ContactsDashboardShow.Upcoming,
				"overdue" => ContactsDashboardShow.Overdue,
				"all" => ContactsDashboardShow.All,
				_ => (ContactsDashboardShow?)null,
			};
			if (list is not { } chosen) return Fail(StatusCodes.Status400BadRequest, "InvalidShow", "Choose logged, upcoming, overdue or all.");
			if (page is < 1 or > MaxPage) return InvalidPage();
			return await dashboard.ActivitiesAsync(CompanyId, UserId, companyId, typeId, employeeUserId, chosen, page, cancellationToken) is { } result
				? Ok(result)
				: Fail(StatusCodes.Status404NotFound, "CompanyNotFound", "There is no such company.");
		}

		/// <summary>The active accounts, or all the others, by name, 50 a page.</summary>
		[HttpGet("/api/contacts/dashboard/accounts")]
		[ProducesResponseType(typeof(ContactsDashboardAccountsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetContactsDashboardAccounts([FromQuery] bool active = true, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			page is < 1 or > MaxPage ? InvalidPage() : Ok(await dashboard.AccountsAsync(CompanyId, UserId, active, page, cancellationToken));

		private const int MaxPage = 1_000_000;

		private ObjectResult InvalidPage() => Fail(StatusCodes.Status400BadRequest, "InvalidPage", "There is no such page.");
	}
}
