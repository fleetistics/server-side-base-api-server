using api_server.Controllers.Base;
using api_server.Controllers.Join;
using api_server.Idempotency;
using db_model.ScheduledReports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace api_server.Roadside
{
	/// <summary>
	/// Roadside &gt; Settings: any signed-in user, everything scoped to the token's company. Errors: 400 ValidationFailed with field errors, 404
	/// ProviderNotFound, 409 SettingsChanged or NameInUse.
	/// </summary>
	public class RoadsideSettingsController(IRoadsideSettingsService settings, IOptions<JoinOptions> portal, IConfiguration configuration) : AuthAPIController
	{
		private const string Route = "/api/roadside/settings";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(RoadsideSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRoadsideSettings(CancellationToken cancellationToken) => Ok(await settings.GetAsync(CompanyId, cancellationToken));

		[HttpPut(Route)]
		[ProducesResponseType(typeof(RoadsideSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveRoadsideSettings([FromBody] RoadsideSettingsSaveDto body, CancellationToken cancellationToken)
		{
			var result = await settings.SaveAsync(CompanyId, UserId, body, PortalUrl(), cancellationToken);
			return result.Outcome == RoadsideSettingsOutcome.Done ? Ok(await settings.GetAsync(CompanyId, cancellationToken)) : Failure(result);
		}

		[HttpPost(Route + "/providers")]
		[Idempotent]
		[ProducesResponseType(typeof(RoadsideProviderDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateRoadsideProvider([FromBody] RoadsideProviderSaveDto body, CancellationToken cancellationToken)
		{
			var result = await settings.SaveProviderAsync(CompanyId, null, body, cancellationToken);
			return result.Outcome == RoadsideSettingsOutcome.Done ? Created($"{Route}/providers/{result.Provider!.Id}", result.Provider) : Failure(result);
		}

		[HttpPut(Route + "/providers/{id:int}")]
		[ProducesResponseType(typeof(RoadsideProviderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateRoadsideProvider([FromRoute] int id, [FromBody] RoadsideProviderSaveDto body, CancellationToken cancellationToken)
		{
			var result = await settings.SaveProviderAsync(CompanyId, id, body, cancellationToken);
			return result.Outcome == RoadsideSettingsOutcome.Done ? Ok(result.Provider) : Failure(result);
		}

		[HttpGet(Route + "/dispatch-options")]
		[ProducesResponseType(typeof(RoadsideDispatchOptionsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRoadsideDispatchOptions(CancellationToken cancellationToken) => Ok(await settings.DispatchOptionsAsync(CompanyId, cancellationToken));

		/// <summary>The configured address of the portal, or the caller's origin when the API's own CORS list allows it (as for scheduled reports).</summary>
		private string? PortalUrl()
		{
			var url = portal.Value.PortalBaseUrl;
			if (string.IsNullOrWhiteSpace(url))
			{
				var origin = Request.Headers.Origin.FirstOrDefault()?.TrimEnd('/');
				var allowed = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
				url = origin != null && allowed.Any(o => o.Trim().TrimEnd('/') == origin) ? origin : null;
			}
			url = url?.Trim().TrimEnd('/');
			return url is { Length: > 0 and <= ScheduledReportLimits.Url } && Uri.TryCreate(url, UriKind.Absolute, out var uri)
				&& (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? url : null;
		}

		private ObjectResult Failure(RoadsideSettingsResult result) => result.Outcome switch
		{
			RoadsideSettingsOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", result.Errors!),
			RoadsideSettingsOutcome.SettingsChanged => Fail(StatusCodes.Status409Conflict, "SettingsChanged", "Someone else saved the roadside settings."),
			RoadsideSettingsOutcome.ProviderNotFound => Fail(StatusCodes.Status404NotFound, "ProviderNotFound", "There is no such provider."),
			RoadsideSettingsOutcome.NameInUse => Fail(StatusCodes.Status409Conflict, "NameInUse", "A provider with this name exists already."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
