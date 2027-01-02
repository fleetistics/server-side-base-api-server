using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SignupReview
{
	/// <summary>
	/// People who registered in the portal, reviewed by the operator's staff. One queue for the platform.
	/// Errors: 400 <c>ValidationFailed</c>; 401 <c>SessionEnded</c>; 403 <c>NotSiteOwner</c>; 404 <c>SignupNotFound</c>; 409 <c>OwnAccount</c>, <c>OperatorUser</c>,
	/// <c>StatusChanged</c>, <c>UserNameTaken</c>.
	/// </summary>
	[TypeFilter(typeof(SignupReviewSiteOwnerFilter))]
	public class SignupReviewController(ISignupReviewService signups) : AuthAPIController
	{
		private const string Route = "/api/signup-review";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(SignupListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetSignups([FromQuery] SignupQuery query, CancellationToken cancellationToken) => Answer(await signups.ListAsync(UserId, query, cancellationToken));

		[HttpGet(Route + "/{userId:int}")]
		[ProducesResponseType(typeof(SignupDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSignup([FromRoute] int userId, CancellationToken cancellationToken) => Answer(await signups.GetAsync(UserId, userId, CompanyId, cancellationToken));

		[HttpPost(Route + "/{userId:int}/approve")]
		[ProducesResponseType(typeof(SignupDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ApproveSignup([FromRoute] int userId, CancellationToken cancellationToken, [FromQuery] bool allowPurchaseOrders = false) =>
			Answer(await signups.ApproveAsync(Caller, userId, allowPurchaseOrders, cancellationToken));

		[HttpPost(Route + "/{userId:int}/block")]
		[ProducesResponseType(typeof(SignupDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> BlockSignup([FromRoute] int userId, [FromBody] SignupReasonDto body, CancellationToken cancellationToken) =>
			Answer(await signups.BlockAsync(Caller, userId, body.Reason, cancellationToken));

		[HttpPost(Route + "/{userId:int}/end-sessions")]
		[ProducesResponseType(typeof(SignupDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> EndSignupSessions([FromRoute] int userId, CancellationToken cancellationToken) => Answer(await signups.EndSessionsAsync(Caller, userId, cancellationToken));

		[HttpPost(Route + "/{userId:int}/unblock")]
		[ProducesResponseType(typeof(SignupDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UnblockSignup([FromRoute] int userId, CancellationToken cancellationToken) => Answer(await signups.UnblockAsync(Caller, userId, cancellationToken));

		[HttpPost(Route + "/{userId:int}/notes")]
		[ProducesResponseType(typeof(SignupDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> AddSignupNote([FromRoute] int userId, [FromBody] SignupNoteDto body, CancellationToken cancellationToken) =>
			Answer(await signups.AddNoteAsync(Caller, userId, body.Text, cancellationToken));

		[HttpGet(Route + "/settings")]
		[ProducesResponseType(typeof(SignupSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSignupSettings(CancellationToken cancellationToken) => Ok(await signups.SettingsAsync(cancellationToken));

		[HttpPost(Route + "/settings/domains")]
		[ProducesResponseType(typeof(SignupSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		public async Task<IActionResult> AddCompetitorDomain([FromBody] SignupDomainDto body, CancellationToken cancellationToken) => Answer(await signups.AddDomainAsync(Caller, body.Domain, cancellationToken));

		[HttpDelete(Route + "/settings/domains")]
		[ProducesResponseType(typeof(SignupSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
		public async Task<IActionResult> RemoveCompetitorDomain([FromQuery] string? domain, CancellationToken cancellationToken) => Answer(await signups.RemoveDomainAsync(Caller, domain, cancellationToken));

		private SignupCaller Caller => new(UserId, CompanyId, SessionId);

		private IActionResult Answer<T>(SignupResult<T> result) => result.Outcome switch
		{
			SignupOutcome.Done => Ok(result.Value),
			SignupOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", result.Errors!),
			SignupOutcome.SessionEnded => Fail(StatusCodes.Status401Unauthorized, "SessionEnded", "Your session has ended. Sign in again."),
			SignupOutcome.SignupNotFound => Fail(StatusCodes.Status404NotFound, "SignupNotFound", "This signup was not found."),
			SignupOutcome.OwnAccount => Fail(StatusCodes.Status409Conflict, "OwnAccount", "You cannot block yourself."),
			SignupOutcome.OperatorUser => Fail(StatusCodes.Status409Conflict, "OperatorUser", "A user of the operator cannot be blocked here."),
			SignupOutcome.StatusChanged => Fail(StatusCodes.Status409Conflict, "StatusChanged", result.Message ?? "Somebody changed this account elsewhere."),
			SignupOutcome.UserNameTaken => Fail(StatusCodes.Status409Conflict, "UserNameTaken", "Another active user has this user name."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
