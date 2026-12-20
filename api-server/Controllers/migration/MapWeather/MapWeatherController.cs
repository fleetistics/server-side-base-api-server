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
		public MapWeatherController(MapWeatherOptions options, IWeatherFieldService fields, IWeatherRadarService radar, IRoadConditionService road, IWeatherForecastService forecast)
		{
			mForecast = forecast;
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
		/// The radar timeline: <c>LatestObserved</c> (unix s), <c>ForecastFrom</c> and <c>ForecastUntil</c> (the newest forecast frame that exists; null when there is none) and <c>StepSeconds</c> 600.
		/// Tiles up to LatestObserved are observed, later ones come from the OpenWeather forecast model. 404 when no observed frame was found.
		/// </summary>
		[HttpGet("/api/map-weather/radar/frames")]
		[ProducesResponseType(typeof(MapWeatherRadarFramesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetRadarFrames(CancellationToken cancellationToken)
		{
			if (!mOptions.Enabled) return weatherOff();
			var result = await mRadar.GetFramesAsync(cancellationToken);
			if (result.Outcome != WeatherRadarOutcome.Done) return radarFailure(result.Outcome);
			Response.Headers.CacheControl = "private, max-age=60";
			return Ok(new MapWeatherRadarFramesDto
			{
				LatestObserved = result.Value!.LatestObserved,
				ForecastFrom = result.Value.ForecastFrom,
				ForecastUntil = result.Value.ForecastUntil,
				StepSeconds = RadarGeometry.FrameStepSeconds,
			});
		}

		/// <summary>
		/// One 256 px PNG tile (XYZ, y from the top) of a radar frame; transparent where there is no echo. Observed frames up to LatestObserved, forecast frames after it up to ForecastUntil (a forecast tile is cacheable for 10 minutes only). 400 for a time that is not a multiple of 600 or more than
		/// 2 hours back, 404 for a time after ForecastUntil, a z outside 0 to 12 or an x or y outside the grid.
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
			// An observed frame never changes; a forecast frame does with the next model run.
			Response.Headers.CacheControl = result.IsForecast ? "private, max-age=600" : "private, max-age=3600, immutable";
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

		/// <summary>
		/// The forecast for one place (metric units: current, 60 minutes, 48 hours, 8 days; no alerts). Exactly one of: <paramref name="deviceId"/> (the server reads that device's position;
		/// a foreign, inactive or hidden device is 404 ForecastDeviceNotFound), <paramref name="lat"/> with <paramref name="lon"/> (a search result or the map centre), or <paramref name="company"/>=true
		/// (the company's stored address; 404 NoCompanyLocation when it has no coordinates, then the portal asks again with the map centre). Places are rounded to 0.05 degrees and kept 10 minutes.
		/// 400 ForecastRequestInvalid; 403/410 as the company map; 503 ForecastNotSubscribed when the provider refuses the key (the account needs the One Call subscription),
		/// 503 WeatherNotConfigured when no key is set; 502 when the provider fails.
		/// </summary>
		[HttpGet("/api/map-weather/forecast")]
		[ProducesResponseType(typeof(MapWeatherForecastDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetForecast([FromQuery] int? deviceId, [FromQuery] double? lat, [FromQuery] double? lon, [FromQuery] bool company, CancellationToken cancellationToken)
		{
			if (!mOptions.Enabled) return weatherOff();
			var modes = (deviceId != null ? 1 : 0) + (lat != null || lon != null ? 1 : 0) + (company ? 1 : 0);
			if (modes != 1) return Fail(StatusCodes.Status400BadRequest, "ForecastRequestInvalid", "Give exactly one of deviceId, lat with lon, or company=true.");
			if ((lat != null || lon != null) && (lat == null || lon == null || !double.IsFinite(lat.Value) || !double.IsFinite(lon.Value) || lat is < -90 or > 90 || lon is < -180 or > 180))
			{
				return Fail(StatusCodes.Status400BadRequest, "ForecastRequestInvalid", "lat must be -90 to 90 and lon -180 to 180, and both are needed.");
			}
			WeatherForecastResult result;
			try
			{
				result = deviceId != null ? await mForecast.ForDeviceAsync(UserId, CompanyId, deviceId.Value, cancellationToken)
					: company ? await mForecast.ForCompanyAsync(UserId, CompanyId, cancellationToken)
					: await mForecast.ForPointAsync(UserId, CompanyId, lat!.Value, lon!.Value, cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				return StatusCode(StatusCodes.Status499ClientClosedRequest);
			}
			switch (result.Outcome)
			{
				case WeatherForecastRequestOutcome.Done:
					Response.Headers.CacheControl = "private, max-age=300";
					return Ok(result.Value);
				case WeatherForecastRequestOutcome.CompanyUnavailable:
					return Fail(StatusCodes.Status410Gone, "CompanyMapGone", "The company map is not available for this company.");
				case WeatherForecastRequestOutcome.Forbidden:
					return Fail(StatusCodes.Status403Forbidden, "CompanyMapForbidden", "You may not see this company's map.");
				case WeatherForecastRequestOutcome.DeviceNotFound:
					return Fail(StatusCodes.Status404NotFound, "ForecastDeviceNotFound", "There is no such vehicle on the map.");
				case WeatherForecastRequestOutcome.NoCompanyLocation:
					return Fail(StatusCodes.Status404NotFound, "NoCompanyLocation", "The company has no stored location.");
				case WeatherForecastRequestOutcome.NotSubscribed:
					return Fail(StatusCodes.Status503ServiceUnavailable, "ForecastNotSubscribed", "The forecast is not available.");
				case WeatherForecastRequestOutcome.NotConfigured:
					return Fail(StatusCodes.Status503ServiceUnavailable, "WeatherNotConfigured", "Weather data is not available.");
				default:
					return Fail(StatusCodes.Status502BadGateway, "WeatherProviderFailed", "The weather provider did not answer. Try again in a minute.");
			}
		}

		private ObjectResult radarFailure(WeatherRadarOutcome outcome) => outcome switch
		{
			WeatherRadarOutcome.NoFrame => Fail(StatusCodes.Status404NotFound, "RadarFrameNotFound", "No radar frame is published right now."),
			WeatherRadarOutcome.OutsideWindow => Fail(StatusCodes.Status404NotFound, "RadarFrameNotFound", "There is no radar frame for that time (after the newest observed frame and the newest forecast frame)."),
			WeatherRadarOutcome.NotNumbers => Fail(StatusCodes.Status400BadRequest, "RadarTileInvalid", "The time, z, x and y must be whole numbers."),
			WeatherRadarOutcome.BadStep => Fail(StatusCodes.Status400BadRequest, "RadarTileInvalid", $"The time must be a multiple of {RadarGeometry.FrameStepSeconds} (unix seconds)."),
			WeatherRadarOutcome.BadAge => Fail(StatusCodes.Status400BadRequest, "RadarTileInvalid", "The time must not be more than 2 hours back."),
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
		private readonly IWeatherForecastService mForecast;
	}
}
