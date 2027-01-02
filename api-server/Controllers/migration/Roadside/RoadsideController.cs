using api_server.Controllers.Base;
using api_server.FleetManagement;
using api_server.Idempotency;
using db_model.FleetManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Roadside
{
	/// <summary>
	/// Roadside &gt; Events: vehicles stopped at the roadside; any signed-in user, everything scoped to the token's company. Errors: 400 ValidationFailed
	/// with field errors, 404 EventNotFound, 409 OpenEventExists (with <c>eventId</c> and <c>number</c>), EventChanged or WorkOrderRefused.
	/// </summary>
	public class RoadsideController(IRoadsideService events, IRoadsideFilesService files) : AuthAPIController
	{
		private const string Route = "/api/roadside/events";
		private const long MaxRequestBytes = IncidentLimits.VideoBytes + 1024 * 1024;

		[HttpGet(Route)]
		[ProducesResponseType(typeof(RoadsideBoardDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRoadsideBoard(CancellationToken cancellationToken) => Ok(await events.BoardAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Route + "/{id:int}")]
		[ProducesResponseType(typeof(RoadsideEventDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetRoadsideEvent([FromRoute] int id, CancellationToken cancellationToken) => Answer(await events.GetAsync(CompanyId, UserId, id, cancellationToken));

		[HttpPost(Route)]
		[Idempotent]
		[ProducesResponseType(typeof(RoadsideEventDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateRoadsideEvent([FromBody] RoadsideEventCreateDto body, CancellationToken cancellationToken)
		{
			var result = await events.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == RoadsideOutcome.Done ? Created($"{Route}/{result.Event!.Id}", result.Event) : Answer(result);
		}

		[HttpPost(Route + "/{id:int}/acknowledge")]
		[Idempotent]
		[ProducesResponseType(typeof(RoadsideEventDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AcknowledgeRoadsideEvent([FromRoute] int id, [FromBody] RoadsideStepDto body, CancellationToken cancellationToken) =>
			Answer(await events.AcknowledgeAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/dispatch")]
		[Idempotent]
		[ProducesResponseType(typeof(RoadsideEventDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DispatchRoadsideEvent([FromRoute] int id, [FromBody] RoadsideDispatchDto body, CancellationToken cancellationToken) =>
			Answer(await events.DispatchAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/resolve")]
		[Idempotent]
		[ProducesResponseType(typeof(RoadsideEventDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ResolveRoadsideEvent([FromRoute] int id, [FromBody] RoadsideResolveDto body, CancellationToken cancellationToken) =>
			Answer(await events.ResolveAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/cancel")]
		[Idempotent]
		[ProducesResponseType(typeof(RoadsideEventDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CancelRoadsideEvent([FromRoute] int id, [FromBody] RoadsideCancelDto body, CancellationToken cancellationToken) =>
			Answer(await events.CancelAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpGet(Route + "/assets/{assetId:int}/position")]
		[ProducesResponseType(typeof(RoadsidePositionDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetRoadsideAssetPosition([FromRoute] int assetId, CancellationToken cancellationToken)
		{
			var position = await events.PositionAsync(UserId, CompanyId, assetId, cancellationToken);
			return position != null ? Ok(position) : Fail(StatusCodes.Status404NotFound, "NoPosition", "No position is available.");
		}

		[HttpPost(Route + "/{id:int}/files")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxRequestBytes)]
		[ProducesResponseType(typeof(RoadsideFileDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddRoadsideFile([FromRoute] int id, [FromHeader(Name = "X-File-Name")] string? fileName, CancellationToken cancellationToken)
		{
			var name = fileName == null ? null : Uri.UnescapeDataString(fileName);
			var result = await files.AddAsync(CompanyId, UserId, id, Request.Body, Request.ContentLength, name, cancellationToken);
			return result.Outcome == IncidentFileOutcome.Done ? Created($"{Route}/{id}/files/{result.File!.Id}", result.File) : Failure(result.Outcome);
		}

		[HttpGet(Route + "/{id:int}/files/{fileId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetRoadsideFile([FromRoute] int id, [FromRoute] int fileId, CancellationToken cancellationToken)
		{
			var result = await files.OpenAsync(CompanyId, UserId, id, fileId, cancellationToken);
			if (result.Outcome != IncidentFileOutcome.Done) return Failure(result.Outcome);
			Response.Headers["X-Content-Type-Options"] = "nosniff";
			Response.Headers["Cache-Control"] = "private";
			Response.Headers.Append("Vary", "Authorization");
			var file = result.File!;
			// A PDF is always a download.
			return file.KindId == IncidentFileKind.Pdf ? File(result.Content!, file.ContentType, file.Name) : File(result.Content!, file.ContentType);
		}

		private IActionResult Answer(RoadsideResult result)
		{
			switch (result.Outcome)
			{
				case RoadsideOutcome.Done:
					return Ok(result.Event);
				case RoadsideOutcome.Invalid:
					return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", result.Errors!);
				case RoadsideOutcome.EventNotFound:
					return Fail(StatusCodes.Status404NotFound, "EventNotFound", "There is no such roadside event.");
				case RoadsideOutcome.EventChanged:
					return Fail(StatusCodes.Status409Conflict, "EventChanged", "Someone else changed this event.");
				case RoadsideOutcome.OrderRefused:
					return Fail(StatusCodes.Status409Conflict, "WorkOrderRefused", result.Detail!);
				default:
					var answer = Fail(StatusCodes.Status409Conflict, "OpenEventExists", "This asset already has an open roadside event.");
					var problem = (ProblemDetails)answer.Value!;
					problem.Extensions["eventId"] = result.OpenId;
					problem.Extensions["number"] = result.OpenNumber;
					return answer;
			}
		}

		private ObjectResult Failure(IncidentFileOutcome outcome)
		{
			var code = outcome.ToString();
			return outcome switch
			{
				IncidentFileOutcome.IncidentNotFound => Fail(StatusCodes.Status404NotFound, "EventNotFound", "There is no such roadside event."),
				IncidentFileOutcome.FileNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such file."),
				IncidentFileOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, code, "File not available."),
				IncidentFileOutcome.FileRejected => FailFields(StatusCodes.Status400BadRequest, code, "Use a JPG, PNG or WebP picture or a PDF of at most 10 MB, or an MP4, MOV, 3GP or WebM video of at most 100 MB.",
					new Dictionary<string, string[]> { ["File"] = ["Use a JPG, PNG or WebP picture or a PDF of at most 10 MB, or an MP4, MOV, 3GP or WebM video of at most 100 MB."] }),
				IncidentFileOutcome.TooManyFiles => Fail(StatusCodes.Status409Conflict, code, $"An event can have at most {IncidentLimits.Files} files."),
				IncidentFileOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}
	}
}
