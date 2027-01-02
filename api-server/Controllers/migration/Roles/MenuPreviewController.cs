using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.RoleGuards
{
	/// <summary>Preview of the portal menu as one of the company's roles. Open to who may list the roles; it changes nothing.</summary>
	public class MenuPreviewController(IMenuPreviewService preview) : AuthAPIController
	{
		[HttpGet("/api/company/roles/{roleId:int}/menu-preview")]
		[ProducesResponseType(typeof(MenuPreviewDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetMenuPreview(int roleId, CancellationToken cancellationToken)
		{
			var result = await preview.GetAsync(UserId, CompanyId, roleId, cancellationToken);
			return result == null ? Fail(StatusCodes.Status404NotFound, "RoleNotFound", "There is no such role that this company can use.") : Ok(result);
		}
	}
}
