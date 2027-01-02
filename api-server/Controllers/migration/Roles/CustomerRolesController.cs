using api_server.Controllers.Base;
using api_server.Controllers.Roles.Dto;
using Microsoft.AspNetCore.Mvc;

namespace api_server.RoleGuards
{
	/// <summary>Portal Admin > Roles > customers' own roles. Only for the site owner's company: every method checks that first.</summary>
	public class CustomerRolesController(ICustomerRolesService roles) : AuthAPIController
	{
		private const string Route = "/api/admin/customer-roles";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(CustomerRoleListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetCustomerRoles([FromQuery] CustomerRoleQueryDto query, CancellationToken cancellationToken)
		{
			if (!await roles.IsSiteOwnerAsync(CompanyId, cancellationToken)) return NotSiteOwner();
			return Ok(await roles.ListAsync(CompanyId, query, cancellationToken));
		}

		[HttpGet(Route + "/{roleId:int}/menu-permissions")]
		[ProducesResponseType(typeof(RoleMenuPermissionsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetCustomerRoleRights(int roleId, CancellationToken cancellationToken)
		{
			if (!await roles.IsSiteOwnerAsync(CompanyId, cancellationToken)) return NotSiteOwner();
			var result = await roles.GetRightsAsync(CompanyId, roleId, cancellationToken);
			return result == null ? Fail(StatusCodes.Status404NotFound, "RoleNotFound", "There is no such customer role.") : Ok(result);
		}

		private ObjectResult NotSiteOwner() => Fail(StatusCodes.Status403Forbidden, "NotSiteOwner", "Only the site owner can see customers' roles.");
	}
}
