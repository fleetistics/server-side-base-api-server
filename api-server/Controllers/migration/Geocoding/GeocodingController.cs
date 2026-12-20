using api_server.Controllers.Base;
using exs.Geocoding;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Geocoding
{
	/// <summary>
	/// Thin HTTP surface of the address lookup (geocoding_spec.md section 7). Any signed-in user may call it: the lookups hold no company data, and the
	/// coordinates come from the client, which already has every position it may send. With <c>Geocoding:Enabled</c> off, both endpoints answer 404.
	/// Errors: 400 <c>ValidationFailed</c> (bad input, with <c>errors</c> per query name), 404 <c>NotFound</c> (switched off), 503 <c>GeocodingUnavailable</c>
	/// (every eligible provider failed; "nothing found" is a 200 with an empty answer). No rate limit of its own in version 1 (decision D2).
	/// </summary>
	public class GeocodingController : AuthAPIController
	{
		public GeocodingController(GeocodingOptions options, IGeocodingService geocoding)
		{
			mOptions = options;
			mGeocoding = geocoding;
		}

		/// <summary>The address at a point. <c>Place</c> is missing when there is none (sea, desert).</summary>
		[HttpGet("/api/geocoding/reverse")]
		[ProducesResponseType(typeof(GeoReverseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> Reverse([FromQuery] GeocodingReverseQuery query, CancellationToken cancellationToken)
		{
			if (!mOptions.Enabled) return switchedOff();
			var result = await mGeocoding.ReverseAsync(query, cancellationToken);
			return result.Outcome == GeocodingOutcome.Done ? Ok(result.Value) : unavailable();
		}

		/// <summary>Places that match a text or a structured address, best first. <c>Places</c> is empty when nothing is found.</summary>
		[HttpGet("/api/geocoding/search")]
		[ProducesResponseType(typeof(GeoSearchDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> Search([FromQuery] GeocodingSearchQuery query, CancellationToken cancellationToken)
		{
			if (!mOptions.Enabled) return switchedOff();
			var result = await mGeocoding.SearchAsync(query, cancellationToken);
			return result.Outcome == GeocodingOutcome.Done ? Ok(result.Value) : unavailable();
		}

		private ObjectResult switchedOff() =>
			Fail(StatusCodes.Status404NotFound, "NotFound", "Address lookup is not available.");

		private ObjectResult unavailable() =>
			Fail(StatusCodes.Status503ServiceUnavailable, "GeocodingUnavailable", "The address lookup did not answer. Try again in a minute.");

		private readonly GeocodingOptions mOptions;
		private readonly IGeocodingService mGeocoding;
	}
}
