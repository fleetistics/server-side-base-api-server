using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.AccountAccess
{
	/// <summary>
	/// The active sessions of the company of the session, for any signed-in user of it. A session of another company does not exist. Errors: 401
	/// <c>SessionEnded</c> (the session of the caller has ended); 404 <c>SessionNotFound</c>; 409 <c>CurrentSession</c>, <c>DeviceSession</c>.
	/// </summary>
	public class AccountAccessController(IAccountAccessService access) : AuthAPIController
	{
		/// <summary>Twenty sessions a page: the one of the caller first, then the last used.</summary>
		[HttpGet("/api/account-access/sessions")]
		[ProducesResponseType(typeof(AccountSessionPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetAccountSessions([FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await access.SessionsAsync(CompanyId, SessionId, search, Math.Clamp(page, 1, 10_000), cancellationToken));

		[HttpPost("/api/account-access/sessions/{id:int}/sign-out")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SignOutAccountSession([FromRoute] int id, CancellationToken cancellationToken) =>
			await access.SignOutAsync(CompanyId, UserId, SessionId, id, cancellationToken) switch
			{
				SignOutOutcome.Done => NoContent(),
				SignOutOutcome.SessionNotFound => Fail(StatusCodes.Status404NotFound, "SessionNotFound", "This session was not found."),
				SignOutOutcome.SessionEnded => CallerEnded(),
				SignOutOutcome.CurrentSession => Fail(StatusCodes.Status409Conflict, "CurrentSession", "You cannot sign out the session you are using."),
				_ => Fail(StatusCodes.Status409Conflict, "DeviceSession", "This device signs in by itself and cannot be signed out here."),
			};

		/// <summary>Ends every session of the company but the caller's and those of devices that sign in by themselves.</summary>
		[HttpPost("/api/account-access/sessions/sign-out-others")]
		[ProducesResponseType(typeof(SignOutOthersResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		public async Task<IActionResult> SignOutOtherAccountSessions(CancellationToken cancellationToken) =>
			await access.SignOutOthersAsync(CompanyId, UserId, SessionId, cancellationToken) is { } signedOut
				? Ok(new SignOutOthersResultDto { SignedOut = signedOut })
				: CallerEnded();

		private ObjectResult CallerEnded() => Fail(StatusCodes.Status401Unauthorized, "SessionEnded", "Your session has ended. Sign in again.");
	}
}
