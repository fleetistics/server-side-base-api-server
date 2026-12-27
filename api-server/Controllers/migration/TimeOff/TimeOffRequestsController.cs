using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.TimeOff;
using Microsoft.AspNetCore.Mvc;

namespace api_server.TimeOff
{
	/// <summary>
	/// Time off of the caller's company. Any member may read, request and decide; every query is scoped to the CompanyId of the token. Nobody decides their own request and
	/// only its person cancels it. There is no edit and no delete. Errors: 400 <c>ValidationFailed</c> (on the field); 404 <c>RequestNotFound</c>; 409
	/// <c>RequestOverlaps</c> (on the field), <c>OwnRequest</c>, <c>NotOwnRequest</c>, <c>RequestNotPending</c>, <c>RequestStarted</c>.
	/// </summary>
	public class TimeOffRequestsController : AuthAPIController
	{
		public TimeOffRequestsController(ITimeOffService timeOff)
		{
			mTimeOff = timeOff;
		}

		/// <summary>
		/// One page. Scope: mine (default) or team. When: upcoming, current or past. Sort: request, employee, type, start, end, days, when, status, approver, submitted;
		/// without one the pending come first, then the latest first day.
		/// </summary>
		[HttpGet("/api/time-off/requests")]
		[ProducesResponseType(typeof(TimeOffPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetTimeOffRequests([FromQuery] string? scope, [FromQuery] string? when, [FromQuery] short? statusId, [FromQuery] string? search,
			[FromQuery] string? sort, [FromQuery] bool descending, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default)
		{
			var query = new TimeOffQuery(scope == "team", when, statusId, search, sort, descending);
			return Ok(await mTimeOff.ListAsync(CompanyId, UserId, query, Math.Max(page, 1), Math.Clamp(pageSize, 1, TimeOffLimits.PageSize), cancellationToken));
		}

		/// <summary>The figures of both tabs and the company's date. No filter changes them.</summary>
		[HttpGet("/api/time-off/requests/summary")]
		[ProducesResponseType(typeof(TimeOffSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetTimeOffSummary(CancellationToken cancellationToken) =>
			Ok(await mTimeOff.SummaryAsync(CompanyId, UserId, cancellationToken));

		/// <summary>Submits the caller's request. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/time-off/requests")]
		[Idempotent]
		[ProducesResponseType(typeof(TimeOffRowDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateTimeOffRequest([FromBody] TimeOffCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mTimeOff.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == TimeOffOutcome.Done ? Created($"/api/time-off/requests/{result.Value!.Id}", result.Value) : Answer(result);
		}

		[HttpPost("/api/time-off/requests/{id:int}/approve")]
		[ProducesResponseType(typeof(TimeOffRowDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ApproveTimeOffRequest([FromRoute] int id, [FromBody] TimeOffDecisionDto body, CancellationToken cancellationToken) =>
			Answer(await mTimeOff.DecideAsync(CompanyId, UserId, id, true, body.Note, cancellationToken));

		[HttpPost("/api/time-off/requests/{id:int}/deny")]
		[ProducesResponseType(typeof(TimeOffRowDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DenyTimeOffRequest([FromRoute] int id, [FromBody] TimeOffDecisionDto body, CancellationToken cancellationToken) =>
			Answer(await mTimeOff.DecideAsync(CompanyId, UserId, id, false, body.Note, cancellationToken));

		[HttpPost("/api/time-off/requests/{id:int}/cancel")]
		[ProducesResponseType(typeof(TimeOffRowDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CancelTimeOffRequest([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await mTimeOff.CancelAsync(CompanyId, UserId, id, cancellationToken));

		private IActionResult Answer(TimeOffResult result)
		{
			var code = result.Outcome.ToString();
			return result.Outcome switch
			{
				TimeOffOutcome.Done => Ok(result.Value),
				TimeOffOutcome.RequestNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such request."),
				TimeOffOutcome.Invalid => Field(StatusCodes.Status400BadRequest, "ValidationFailed", result),
				TimeOffOutcome.RequestOverlaps => Field(StatusCodes.Status409Conflict, code, result),
				TimeOffOutcome.OwnRequest => Fail(StatusCodes.Status409Conflict, code, "You cannot decide your own request."),
				TimeOffOutcome.NotOwnRequest => Fail(StatusCodes.Status409Conflict, code, "Only the person of the request can cancel it."),
				TimeOffOutcome.RequestNotPending => Fail(StatusCodes.Status409Conflict, code, result.Message!),
				TimeOffOutcome.RequestStarted => Fail(StatusCodes.Status409Conflict, code, "This time off has already started."),
				_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
			};
		}

		private ObjectResult Field(int status, string code, TimeOffResult result) =>
			FailFields(status, code, result.Message!, new Dictionary<string, string[]> { [result.Field!] = [result.Message!] });

		private readonly ITimeOffService mTimeOff;
	}
}
