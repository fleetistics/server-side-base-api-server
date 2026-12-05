using api_server.Auth;
using db_model.Companies;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Controllers.Base
{
	[Produces("application/json")]
	[ApiController]
	[Route("api/[controller]/[action]")]
	[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
	public class BaseAPIController : ControllerBase
	{
		protected BaseAPIController() { }

		// The caller's current company, from the access token. Every session has one (CompanyConsts.PublicCompanyId when the
		// user has no other), so every token carries the claim. A token without it was issued before the company became
		// required; such tokens live at most JwtOptions.AccessTokenMinutes, and until they are gone they count as the public company.
		protected int CompanyId
		{
			get
			{
				var value = User.FindFirst(TokenService.CompanyIdClaim)?.Value;
				return value is null ? CompanyConsts.PublicCompanyId : int.Parse(value);
			}
		}

		// RFC 7807 ProblemDetails, consistent with the global exception handler.
		// The traceId extension is added by AddProblemDetails() in Program.cs.
		protected ObjectResult ErrorResult() => Problem(statusCode: 500);
		protected ObjectResult ErrorResult(string message) => Problem(detail: message, statusCode: 500);
	}
}
