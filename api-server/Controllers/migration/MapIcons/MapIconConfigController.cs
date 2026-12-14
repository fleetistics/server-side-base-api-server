using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.MapIcons
{
	/// <summary>
	/// The icon configuration the map draws with (companyMapIcons_spec.md section 6.1). Open to every Active user of the caller's company
	/// (403 <c>NotAllowed</c> otherwise); the company always comes from the access token.
	/// </summary>
	public class MapIconConfigController : AuthAPIController
	{
		public MapIconConfigController(IMapIconConfigService config)
		{
			mConfig = config;
		}

		/// <summary>
		/// The company's rows and all platform rows with the files they use; the client runs the resolution chain. The <c>ETag</c> is the
		/// config version, and <c>If-None-Match</c> with the current version gets 304 without reading the rows.
		/// </summary>
		[HttpGet("/api/company/map-icons/config")]
		[ProducesResponseType(typeof(MapIconConfigDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status304NotModified)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetConfig(CancellationToken cancellationToken)
		{
			var result = await mConfig.GetAsync(UserId, CompanyId, KnownVersion(), cancellationToken);
			if (result.Outcome == MapIconOutcome.NotAllowed)
			{
				return Fail(StatusCodes.Status403Forbidden, nameof(MapIconOutcome.NotAllowed), "You are not an active member of this company.");
			}
			if (result.Outcome != MapIconOutcome.Done)
			{
				throw new InvalidOperationException($"Unhandled outcome {result.Outcome}");
			}

			// private: it depends on the company. no-cache: always revalidate with If-None-Match, which is cheap (one version read).
			Response.Headers.ETag = $"\"{result.Value!.Version}\"";
			Response.Headers.CacheControl = "private, no-cache";
			return result.Value.NotModified ? StatusCode(StatusCodes.Status304NotModified) : Ok(result.Value.Config);
		}

		/// <summary>The version in <c>If-None-Match</c> (quotes and a weak prefix removed), or null. Only a single value counts.</summary>
		private string? KnownVersion()
		{
			var header = Request.Headers.IfNoneMatch.ToString().Trim();
			if (header.Length == 0 || header.Contains(','))
			{
				return null;
			}
			if (header.StartsWith("W/", StringComparison.Ordinal))
			{
				header = header[2..];
			}
			return header.Trim('"');
		}

		private readonly IMapIconConfigService mConfig;
	}
}
