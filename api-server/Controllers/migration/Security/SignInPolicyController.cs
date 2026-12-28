using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Security
{
	/// <summary>
	/// Security ▸ Settings: the sign-in rules of the company of the session, for any signed-in user of it. Errors: 400 <c>ValidationFailed</c> (on the
	/// field); 409 <c>SignInPolicyChanged</c>.
	/// </summary>
	public class SignInPolicyController(ISignInPolicyService policy) : AuthAPIController
	{
		[HttpGet("/api/security/settings")]
		[ProducesResponseType(typeof(SignInPolicyDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSignInPolicy(CancellationToken cancellationToken) => Ok(await policy.GetAsync(CompanyId, UserId, cancellationToken));

		[HttpPut("/api/security/settings")]
		[ProducesResponseType(typeof(SignInPolicyDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveSignInPolicy([FromBody] SignInPolicySaveDto body, CancellationToken cancellationToken)
		{
			var result = await policy.SaveAsync(CompanyId, UserId, SessionId, body, cancellationToken);
			return result.Outcome switch
			{
				SignInPolicyOutcome.Done => Ok(result.Value),
				SignInPolicyOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", result.Errors!),
				_ => Fail(StatusCodes.Status409Conflict, "SignInPolicyChanged", "Someone else changed these settings. Load the latest version."),
			};
		}

		/// <summary>Twenty people a page, by name, with their two-factor state.</summary>
		[HttpGet("/api/security/settings/people")]
		[ProducesResponseType(typeof(SignInPeoplePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSignInPeople([FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await policy.PeopleAsync(CompanyId, search, Math.Clamp(page, 1, 10_000), cancellationToken));
	}
}
