using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.AdminDashboard
{
	/// <summary>The numbers of the Admin dashboard, for any signed-in user, always of the caller's company. Each part has its own endpoint.</summary>
	public class AdminDashboardController(IAdminDashboardService dashboard) : AuthAPIController
	{
		[HttpGet("/api/admin-dashboard/users")]
		[ProducesResponseType(typeof(AdminUsersDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetUsers(CancellationToken cancellationToken) => Ok(await dashboard.UsersAsync(CompanyId, cancellationToken));

		[HttpGet("/api/admin-dashboard/billing")]
		[ProducesResponseType(typeof(AdminBillingDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetBilling(CancellationToken cancellationToken) => Ok(await dashboard.BillingAsync(CompanyId, cancellationToken));

		[HttpGet("/api/admin-dashboard/organization")]
		[ProducesResponseType(typeof(AdminOrganizationDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOrganization(CancellationToken cancellationToken) => Ok(await dashboard.OrganizationAsync(CompanyId, UserId, cancellationToken));
	}
}
