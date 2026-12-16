using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.MapWeather
{
	/// <summary>
	/// Thin HTTP surface of the map weather layers (companyMapWeather_spec.md section 4). Every call needs the portal's bearer token.
	/// With the MapWeather:Enabled switch off, the layer list is empty and every data endpoint answers 404.
	/// </summary>
	public class MapWeatherController : AuthAPIController
	{
		public MapWeatherController(MapWeatherOptions options, IWeatherFieldService fields, IWeatherRadarService radar, IRoadConditionService road)
		{
			mRoad = road;
			mRadar = radar;
			mOptions = options;
			mFields = fields;
		}

		/// <summary>The layers the dropdown offers, the same for every caller. <c>Enabled: false</c> and no layers when the switch is off.</summary>
		[HttpGet("/api/map-weather/layers")]
		[ProducesResponseType(typeof(MapWeatherLayersDto), StatusCodes.Status200OK)]
		public IActionResult GetLayers()
		{
			Response.Headers.CacheControl = "private, max-age=300";
			return Ok(WeatherLayerRegistry.ToDto(mOptions.Enabled));
		}

		/// <summary>
		/// The provider's picture of a data layer for one hour (<paramref name="hour"/>: unix seconds, a multiple of 3600), byte for byte, with X-Weather-Scale and X-Weather-Offset.
		/// 404 for a key that is not a field layer or a frame the provider does not have; 400 for an hour that is off the hour or outside the layer's window;
		/// 502 when the provider fails; 503 when its key is not configured.
		/// </summary>
		[HttpGet("/api/map-weather/fields/{key}/{hour}")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "image/jpeg")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetField([FromRoute] string key, [FromRoute] long hour, CancellationToken cancellationToken)
		{
			if (!mOptions.Enabled) return weatherOff();
			var result = await mFields.GetFieldAsync(key, hour, cancellationToken);
			switch (result.Outcome)
			{
				case WeatherFieldOutcome.Done:
					var inv = System.Globalization.CultureInfo.InvariantCulture;
					Response.Headers["X-Weather-Scale"] = result.Scale.ToString("R", inv);
					Response.Headers["X-Weather-Offset"] = result.Offset.ToString("R", inv);
					// The portal may be another origin; without this the browser hides these two headers from it.
					Response.Headers.AccessControlExposeHeaders = "X-Weather-Scale, X-Weather-Offset";
					Response.Headers.CacheControl = result.IsPast ? "private, max-age=86400" : "private, max-age=900";
					return File(result.Bytes!, "image/jpeg");
				case WeatherFieldOutcome.UnknownLayer:
					return Fail(StatusCodes.Status404NotFound, "WeatherLayerNotFound", "There is no such weather layer.");
				case WeatherFieldOutcome.BadHour:
					return Fail(StatusCodes.Status400BadRequest, "WeatherHourInvalid", "That hour is not available for this weather layer.");
				case WeatherFieldOutcome.FrameMissing:
					return Fail(StatusCodes.Status404NotFound, "WeatherFrameNotFound", "This weather picture is not available yet.");
				case WeatherFieldOutcome.NotConfigured:
					return Fail(StatusCodes.Status503ServiceUnavailable, "WeatherNotConfigured", "Weather data is not available.");
				default:
					return Fail(StatusCodes.Status502BadGateway, "WeatherProviderFailed", "The weather provider did not answer. Try again in a minute.");
			}
		}

		/// <summary>The newest published radar frame, <c>{ "Time": unix seconds }</c>, a multiple of 600. 404 when none was found in the last 3 hours.</summary>
		[HttpGet("/api/map-weather/radar/latest")]
		[ProducesResponseType(typeof(MapWeatherRadarLatestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetRadarLatest(CancellationToken cancellationToken)
		{
			if (!mOptions.Enabled) return weatherOff();
			var result = await mRadar.GetLatestAsync(cancellationToken);
			if (result.Outcome != WeatherRadarOutcome.Done) return radarFailure(result.Outcome);
			Response.Headers.CacheControl = "private, max-age=60";
			return Ok(new MapWeatherRadarLatestDto { Time = result.Value });
		}

		/// <summary>
		/// One 256 px PNG tile (XYZ, y from the top) of a radar frame; transparent where there is no echo. 400 for a time that is not a multiple of 600 or is outside the last
		/// 2 hours, a z outside 0 to 12 or an x or y outside the grid.
		/// </summary>
		[HttpGet("/api/map-weather/radar/{time}/{z}/{x}/{y}.png")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "image/png")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetRadarTile([FromRoute] string time, [FromRoute] string z, [FromRoute] string x, [FromRoute] string y, CancellationToken cancellationToken)
		{
			if (!mOptions.Enabled) return weatherOff();
			var result = await mRadar.GetTileAsync(time, z, x, y, cancellationToken);
			if (result.Outcome != WeatherRadarOutcome.Done) return radarFailure(result.Outcome);
			Response.Headers.CacheControl = "private, max-age=3600, immutable";
			return File(result.Value!, "image/png");
		}

		/// <summary>
		/// The road state at the current position of every visible device of the caller's company. The server reads the positions; a hidden (private) device is left out.
		/// 403 when the caller is not an active user of the company; 410 when the company is not an active Account company; 503 when the Road Risk key is not configured.
		/// </summary>
		[HttpGet("/api/map-weather/road")]
		[ProducesResponseType(typeof(MapWeatherRoadDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetRoad(CancellationToken cancellationToken)
		{
			if (!mOptions.Enabled) return weatherOff();
			RoadResult result;
			try
			{
				result = await mRoad.GetRoadAsync(UserId, CompanyId, cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The client went away (timeout, tab closed, a newer poll); nobody reads this response.
				return StatusCode(StatusCodes.Status499ClientClosedRequest);
			}
			return result.Outcome switch
			{
				RoadOutcome.CompanyUnavailable => Fail(StatusCodes.Status410Gone, "CompanyMapGone", "The company map is not available for this company."),
				RoadOutcome.Forbidden => Fail(StatusCodes.Status403Forbidden, "CompanyMapForbidden", "You may not see this company's map."),
				RoadOutcome.NotConfigured => Fail(StatusCodes.Status503ServiceUnavailable, "WeatherNotConfigured", "Weather data is not available."),
				_ => Ok(result.Value),
			};
		}

		private ObjectResult radarFailure(WeatherRadarOutcome outcome) => outcome switch
		{
			WeatherRadarOutcome.NoFrame => Fail(StatusCodes.Status404NotFound, "RadarFrameNotFound", "No radar frame is published right now."),
			WeatherRadarOutcome.NotNumbers => Fail(StatusCodes.Status400BadRequest, "RadarTileInvalid", "The time, z, x and y must be whole numbers."),
			WeatherRadarOutcome.BadStep => Fail(StatusCodes.Status400BadRequest, "RadarTileInvalid", $"The time must be a multiple of {RadarGeometry.FrameStepSeconds} (unix seconds)."),
			WeatherRadarOutcome.BadAge => Fail(StatusCodes.Status400BadRequest, "RadarTileInvalid", "The time must be within the last 2 hours."),
			WeatherRadarOutcome.BadZoom => Fail(StatusCodes.Status400BadRequest, "RadarTileInvalid", $"The z must be 0 to {RadarGeometry.MaxZoom}."),
			WeatherRadarOutcome.BadTile => Fail(StatusCodes.Status400BadRequest, "RadarTileInvalid", "The x and y must be inside the tile grid of that z."),
			WeatherRadarOutcome.NotConfigured => Fail(StatusCodes.Status503ServiceUnavailable, "WeatherNotConfigured", "Weather data is not available."),
			_ => Fail(StatusCodes.Status502BadGateway, "WeatherProviderFailed", "The weather provider did not answer. Try again in a minute."),
		};

		private ObjectResult weatherOff() => Fail(StatusCodes.Status404NotFound, "MapWeatherOff", "Weather is not available.");

		private readonly MapWeatherOptions mOptions;
		private readonly IWeatherFieldService mFields;
		private readonly IWeatherRadarService mRadar;
		private readonly IRoadConditionService mRoad;
	}
}
