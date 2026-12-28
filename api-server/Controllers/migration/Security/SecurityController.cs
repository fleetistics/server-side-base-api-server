using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Security
{
	/// <summary>The sign-in protection of the company of the session, read only, for any signed-in user of it.</summary>
	public class SecurityController(ISecurityService security) : AuthAPIController
	{
		[HttpGet("/api/security/overview")]
		[ProducesResponseType(typeof(SecurityOverviewDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSecurityOverview(CancellationToken cancellationToken) => Ok(await security.OverviewAsync(CompanyId, cancellationToken));

		/// <summary>Twenty people a page, by name.</summary>
		[HttpGet("/api/security/without-two-factor")]
		[ProducesResponseType(typeof(SecurityPeoplePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetPeopleWithoutTwoFactor([FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await security.WithoutTwoFactorAsync(CompanyId, search, Math.Clamp(page, 1, 10_000), cancellationToken));
	}
}
