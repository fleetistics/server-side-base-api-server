using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.MapIcons
{
	/// <summary>
	/// Which icon and colour the map draws for a slot of category, kind and state (companyMapIcons_spec.md sections 5 and 6.5). The platform's
	/// rows are the portal owner's; a company's own rows are written by any Active member of the caller's company (the company always comes
	/// from the access token, never from the request). Error codes: 403 <c>NotAllowed</c>, 404 <c>MapIconAssignmentNotFound</c>,
	/// 400 <c>Invalid</c> (with <c>errors</c> per field), 409 <c>MapIconChanged</c>.
	/// </summary>
	public class MapIconAssignmentController : AuthAPIController
	{
		public MapIconAssignmentController(IMapIconAssignmentService assignments)
		{
			mAssignments = assignments;
		}

		/// <summary>The rows of one scope: <c>platform</c> (portal owner) or <c>company</c> (the caller's own company).</summary>
		[HttpGet("/api/map-icons/assignments")]
		[ProducesResponseType(typeof(List<MapIconAssignmentDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetAssignments([FromQuery] string scope, CancellationToken cancellationToken) =>
			Answer(await mAssignments.ListAsync(UserId, CompanyId, (scope ?? "").Trim().ToLowerInvariant(), cancellationToken));

		/// <summary>Sets the icon and colour of a slot, creating the row or changing the one the slot has. Choosing what it already has changes nothing.</summary>
		[HttpPut("/api/map-icons/assignments")]
		[ProducesResponseType(typeof(MapIconAssignmentDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetAssignment([FromBody] MapIconAssignmentSetRequest request, CancellationToken cancellationToken) =>
			Answer(await mAssignments.SetAsync(UserId, CompanyId, request, cancellationToken));

		/// <summary>Deletes a row: for a company this is "reset to default". A platform row needs the portal owner; another company's row is 404.</summary>
		[HttpDelete("/api/map-icons/assignments/{assignmentId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeleteAssignment([FromRoute] int assignmentId, CancellationToken cancellationToken)
		{
			var result = await mAssignments.DeleteAsync(UserId, CompanyId, assignmentId, cancellationToken);
			return result.Outcome == MapIconOutcome.Done ? NoContent() : Failure(result.Outcome, result.Message, result.Errors);
		}

		/// <summary>Resets every changed icon of the caller's own company to the default and says how many there were.</summary>
		[HttpPost("/api/map-icons/assignments/reset-company")]
		[ProducesResponseType(typeof(MapIconResetResponseData), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ResetCompany(CancellationToken cancellationToken)
		{
			var result = await mAssignments.ResetCompanyAsync(UserId, CompanyId, cancellationToken);
			return result.Outcome == MapIconOutcome.Done ? Ok(new MapIconResetResponseData { Reset = result.Value }) : Failure(result.Outcome, result.Message, result.Errors);
		}

		/// <summary>What the map draws for a slot of the caller's company and which step of the chain chose it. An unknown kind or state resolves as no kind or state.</summary>
		[HttpGet("/api/map-icons/resolve")]
		[ProducesResponseType(typeof(MapIconResolveResponseData), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> Resolve([FromQuery] string category, [FromQuery] string? kind, [FromQuery] string? state, CancellationToken cancellationToken) =>
			Answer(await mAssignments.ResolveAsync(UserId, CompanyId, category, kind, state, cancellationToken));

		private IActionResult Answer<T>(MapIconResult<T> result) =>
			result.Outcome == MapIconOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message, result.Errors);

		private ObjectResult Failure(MapIconOutcome outcome, string? message, IDictionary<string, string[]>? errors) => outcome switch
		{
			MapIconOutcome.NotAllowed => Fail(StatusCodes.Status403Forbidden, nameof(MapIconOutcome.NotAllowed), message ?? "You cannot change these icons."),
			MapIconOutcome.NotFound => Fail(StatusCodes.Status404NotFound, "MapIconAssignmentNotFound", message ?? "There is no such assignment."),
			MapIconOutcome.Invalid when errors != null => FailFields(StatusCodes.Status400BadRequest, nameof(MapIconOutcome.Invalid), message ?? "The request is not valid.", errors),
			MapIconOutcome.Conflict => Fail(StatusCodes.Status409Conflict, "MapIconChanged", "The icons changed while this was being saved. Reload and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IMapIconAssignmentService mAssignments;
	}
}
