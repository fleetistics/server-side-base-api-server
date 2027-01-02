using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Geofences: the zones of the caller's company and the crossings recorded for them. Any member of the company may read and write; every query is scoped
	/// to the CompanyId of the token. Errors: 400 <c>ValidationFailed</c>, 400 <c>FleetGroupNotFound</c> / <c>AssetNotFound</c> (on the applies-to field),
	/// 404 <c>GeofenceNotFound</c>, 409 <c>GeofenceChanged</c>.
	/// </summary>
	public class GeofencesController : AuthAPIController
	{
		public GeofencesController(IGeofencesService geofences)
		{
			mGeofences = geofences;
		}

		/// <summary>The company's zones, and the box around its assets' current positions.</summary>
		[HttpGet("/api/fleet/geofences")]
		[ProducesResponseType(typeof(FleetGeofenceListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetGeofences(CancellationToken cancellationToken)
		{
			return Ok(await mGeofences.ListAsync(CompanyId, cancellationToken));
		}

		/// <summary>Today's counts in the company's time zone and the latest 50 events. Show: today or alerts (today's alerts) picks the events from those.</summary>
		[HttpGet("/api/fleet/geofences/activity")]
		[ProducesResponseType(typeof(FleetGeofenceActivityDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetGeofenceActivity(CancellationToken cancellationToken, [FromQuery] string? show = null)
		{
			if (show is not (null or "today" or "alerts"))
				return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", new Dictionary<string, string[]> { ["Show"] = ["There is no such filter."] });
			return Ok(await mGeofences.ActivityAsync(CompanyId, UserId, show, cancellationToken));
		}

		/// <summary>Adds a zone. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/geofences")]
		[Idempotent]
		[ProducesResponseType(typeof(FleetGeofenceDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateGeofence([FromBody] FleetGeofenceCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mGeofences.CreateAsync(CompanyId, body, cancellationToken);
			return result.Outcome == GeofenceOutcome.Done ? Created($"/api/fleet/geofences/{result.Value!.Id}", result.Value) : Failure(result.Outcome);
		}

		/// <summary>Changes the fields that are sent.</summary>
		[HttpPatch("/api/fleet/geofences/{geofenceId:int}")]
		[ProducesResponseType(typeof(FleetGeofenceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchGeofence([FromRoute] int geofenceId, [FromBody] FleetGeofencePatchDto body, CancellationToken cancellationToken)
		{
			var result = await mGeofences.PatchAsync(CompanyId, geofenceId, body, cancellationToken);
			return result.Outcome == GeofenceOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Deletes a zone; its events stay. A repeated delete answers 404.</summary>
		[HttpDelete("/api/fleet/geofences/{geofenceId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteGeofence([FromRoute] int geofenceId, CancellationToken cancellationToken)
		{
			var outcome = await mGeofences.DeleteAsync(CompanyId, geofenceId, cancellationToken);
			return outcome == GeofenceOutcome.Done ? NoContent() : Failure(outcome);
		}

		private ObjectResult Failure(GeofenceOutcome outcome)
		{
			ObjectResult Field(string field, string text) =>
				FailFields(StatusCodes.Status400BadRequest, outcome.ToString(), text, new Dictionary<string, string[]> { [field] = [text] });
			return outcome switch
			{
				GeofenceOutcome.GeofenceNotFound => Fail(StatusCodes.Status404NotFound, nameof(GeofenceOutcome.GeofenceNotFound), "There is no such zone."),
				GeofenceOutcome.FleetGroupNotFound => Field("AppliesTo.FleetGroupId", "That group no longer exists."),
				GeofenceOutcome.AssetNotFound => Field("AppliesTo.AssetIds", "A chosen asset is not available."),
				GeofenceOutcome.GeofenceChanged => Fail(StatusCodes.Status409Conflict, nameof(GeofenceOutcome.GeofenceChanged), "Someone else changed this zone. Reload it and try again."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IGeofencesService mGeofences;
	}
}
