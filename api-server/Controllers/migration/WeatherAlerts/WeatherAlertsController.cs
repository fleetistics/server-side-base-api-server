using System.IO.Compression;
using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.WeatherAlerts
{
	/// <summary>
	/// What the company map needs about weather alerts besides the light rows of the map context (companyMapWeather_v2_plan.md S4 refs and S5): names and colours, the shapes,
	/// and one alert's text. Alerts are the same for every company; the company only decides which vehicles are shown and who may ask (403 / 410 as the map context does).
	/// </summary>
	public class WeatherAlertsController(IWeatherAlertQueryService alerts, IWeatherAlertStatusService status) : AuthAPIController
	{
		/// <summary>
		/// Is the alert feeder alive? <c>Stale</c> is true when the feeder's lifecycle job has not finished a run for <c>WeatherAlerts:FeederStaleSeconds</c> (default 180), or the newest OpenWeather push is older than
		/// <c>WeatherAlerts:OpenWeatherStaleMinutes</c> (default 30); <c>StaleReasons</c> says which. For an active member of the company; the answer has no company data and is cached about 30 s.
		/// </summary>
		[HttpGet("/api/weather-alerts/status")]
		[ProducesResponseType(typeof(WeatherAlertStatusDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetStatus(CancellationToken cancellationToken)
		{
			var result = await status.GetAsync(UserId, CompanyId, cancellationToken);
			if (result.Outcome == WeatherAlertQueryOutcome.Forbidden) return Fail(StatusCodes.Status403Forbidden, "CompanyMapForbidden", "You are not an active member of this company.");
			if (result.Outcome == WeatherAlertQueryOutcome.CompanyUnavailable) return Fail(StatusCodes.Status410Gone, "CompanyMapGone", "This company has no map.");
			Response.Headers.CacheControl = "private, no-store";
			return Ok(result.Value);
		}

		/// <summary>Kinds (with the icon kind when assigned), levels with colours and severities. <c>ETag</c> + <c>If-None-Match</c> gives 304.</summary>
		[HttpGet("/api/weather-alerts/refs")]
		[ProducesResponseType(typeof(WeatherAlertRefsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status304NotModified)]
		public async Task<IActionResult> GetRefs(CancellationToken cancellationToken)
		{
			var result = await alerts.GetRefsAsync(KnownVersion(), cancellationToken);
			Response.Headers.ETag = $"\"{result.Version}\"";
			Response.Headers.CacheControl = "private, no-cache";
			return result.Outcome == WeatherAlertQueryOutcome.NotModified ? StatusCode(StatusCodes.Status304NotModified) : Ok(result.Value);
		}

		/// <summary>
		/// GeoJSON FeatureCollection of the simplified area of every active alert; each feature has only <c>id</c> and <c>areaVersion</c>. <c>includeMarine=false</c> leaves marine alerts out.
		/// ETag, gzip when the client accepts it. A shape that changed shows as another <c>areaVersion</c>.
		/// </summary>
		[HttpGet("/api/weather-alerts/areas")]
		[Produces("application/geo+json")]
		[ProducesResponseType(StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status304NotModified)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetAreas([FromQuery] bool includeMarine = true, CancellationToken cancellationToken = default)
		{
			// The marine switch is part of the address, so it is part of the version too.
			var known = KnownVersion();
			var result = await alerts.GetAreasAsync(UserId, CompanyId, includeMarine, known == null ? null : StripMarineSuffix(known, includeMarine), cancellationToken);
			if (Denied(result.Outcome) is { } problem) return problem;
			var version = result.Version + (includeMarine ? "" : "-nm");
			Response.Headers.ETag = $"\"{version}\"";
			Response.Headers.CacheControl = "private, no-cache";
			Response.Headers.Vary = "Accept-Encoding";
			return result.Outcome == WeatherAlertQueryOutcome.NotModified ? StatusCode(StatusCodes.Status304NotModified) : GeoJson(result.Value!.Body);
		}

		/// <summary>
		/// The full area of one alert (GeoJSON Feature), simplified to about 0.001 degrees when it is very large. With <c>v</c> equal to the current <c>areaVersion</c> the answer never
		/// changes, so it is cached for a year; without or with another <c>v</c> it is the current shape and must be revalidated.
		/// </summary>
		[HttpGet("/api/weather-alerts/{id:int}/area")]
		[Produces("application/geo+json")]
		[ProducesResponseType(StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetArea([FromRoute] int id, [FromQuery(Name = "v")] int? version, CancellationToken cancellationToken)
		{
			var result = await alerts.GetAreaAsync(UserId, CompanyId, id, version, cancellationToken);
			if (Denied(result.Outcome) is { } problem) return problem;
			if (result.Outcome == WeatherAlertQueryOutcome.NotFound) return Fail(StatusCodes.Status404NotFound, "WeatherAlertNotFound", "No such alert, or it has no area.");
			Response.Headers.CacheControl = result.Value!.Immutable ? "public, max-age=31536000, immutable" : "private, no-cache";
			Response.Headers.Vary = "Accept-Encoding";
			return GeoJson(result.Value.Body);
		}

		/// <summary>One alert: description and instructions (English and French), sender, level, severity, urgency, certainty, times, and the caller's visible vehicles in it (now, or left in the last 24 hours).</summary>
		[HttpGet("/api/weather-alerts/{id:int}")]
		[ProducesResponseType(typeof(WeatherAlertDetailsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetDetails([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await alerts.GetDetailsAsync(UserId, CompanyId, id, cancellationToken);
			if (Denied(result.Outcome) is { } problem) return problem;
			if (result.Outcome == WeatherAlertQueryOutcome.NotFound) return Fail(StatusCodes.Status404NotFound, "WeatherAlertNotFound", "No such alert.");
			Response.Headers.CacheControl = "private, no-store";
			return Ok(result.Value);
		}

		private IActionResult? Denied(WeatherAlertQueryOutcome outcome) => outcome switch
		{
			WeatherAlertQueryOutcome.Forbidden => Fail(StatusCodes.Status403Forbidden, "CompanyMapForbidden", "You are not an active member of this company."),
			WeatherAlertQueryOutcome.CompanyUnavailable => Fail(StatusCodes.Status410Gone, "CompanyMapGone", "This company has no map."),
			_ => null,
		};

		/// <summary>The body, gzip-compressed when the client accepts it (the shapes compress about 3 to 4 times).</summary>
		private IActionResult GeoJson(byte[] body)
		{
			if (Request.Headers.AcceptEncoding.ToString().Contains("gzip", StringComparison.OrdinalIgnoreCase))
			{
				using var output = new MemoryStream();
				using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true)) gzip.Write(body);
				Response.Headers.ContentEncoding = "gzip";
				return File(output.ToArray(), "application/geo+json");
			}
			return File(body, "application/geo+json");
		}

		/// <summary>The version in <c>If-None-Match</c> (quotes and a weak prefix removed), or null. Only a single value counts.</summary>
		private string? KnownVersion()
		{
			var header = Request.Headers.IfNoneMatch.ToString().Trim();
			if (header.Length == 0 || header.Contains(',')) return null;
			if (header.StartsWith("W/", StringComparison.Ordinal)) header = header[2..];
			return header.Trim('"');
		}

		/// <summary>The marine switch is in the ETag as a suffix; a tag made for the other setting never matches.</summary>
		private static string? StripMarineSuffix(string known, bool includeMarine)
		{
			var hasSuffix = known.EndsWith("-nm", StringComparison.Ordinal);
			if (hasSuffix == includeMarine) return null;
			return hasSuffix ? known[..^3] : known;
		}
	}
}
