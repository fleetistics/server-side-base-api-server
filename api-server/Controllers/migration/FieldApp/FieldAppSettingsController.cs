using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FieldApp
{
	/// <summary>
	/// Admin &gt; Field App: what the company's field app shows and allows; any signed-in user, everything scoped to the token's company. Saving
	/// writes a new version. Errors: 400 ValidationFailed with field errors, 409 SettingsChanged (with <c>savedBy</c> and <c>savedAt</c>).
	/// </summary>
	public class FieldAppSettingsController(IFieldAppSettingsService service) : AuthAPIController
	{
		private const string Route = "/api/field-app/settings";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(FieldAppSettingsPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetFieldAppSettings(CancellationToken cancellationToken) => Ok(await service.GetAsync(CompanyId, cancellationToken));

		[HttpPut(Route)]
		[ProducesResponseType(typeof(FieldAppSettingsPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveFieldAppSettings([FromBody] FieldAppSaveSettingsDto request, CancellationToken cancellationToken) =>
			Answer(await service.SaveAsync(CompanyId, UserId, request, cancellationToken));

		/// <summary>A new version with the defaults and without overrides.</summary>
		[HttpPost(Route + "/restore")]
		[ProducesResponseType(typeof(FieldAppSettingsPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RestoreFieldAppSettings([FromBody] FieldAppRestoreSettingsDto request, CancellationToken cancellationToken) =>
			Answer(await service.RestoreAsync(CompanyId, UserId, request.BaseNumber, cancellationToken));

		/// <summary>What unsaved settings would give one member, or everyone. Nothing is stored.</summary>
		[HttpPost(Route + "/preview")]
		[ProducesResponseType(typeof(FieldAppPreviewDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> PreviewFieldAppSettings([FromBody] FieldAppPreviewRequestDto request, CancellationToken cancellationToken)
		{
			var preview = await service.PreviewAsync(CompanyId, request, cancellationToken);
			return preview != null ? Ok(preview) : FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Choose a member of the company.",
				new Dictionary<string, string[]> { ["UserId"] = ["Choose a member of the company."] });
		}

		/// <summary>For the app: what applies to the signed-in user.</summary>
		[HttpGet(Route + "/mine")]
		[ProducesResponseType(typeof(FieldAppEffectiveDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyFieldAppSettings(CancellationToken cancellationToken) => Ok(await service.MineAsync(CompanyId, UserId, cancellationToken));

		private IActionResult Answer(FieldAppSaveResult result)
		{
			if (result.Outcome == FieldAppSaveOutcome.Invalid)
				return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the settings.", result.Errors!);
			if (result.Outcome == FieldAppSaveOutcome.Done) return Ok(result.Page);
			var answer = Fail(StatusCodes.Status409Conflict, "SettingsChanged", "Somebody else saved the settings in the meantime.");
			var problem = (ProblemDetails)answer.Value!;
			problem.Extensions["savedBy"] = result.Page!.SavedByName;
			problem.Extensions["savedAt"] = result.Page.SavedAt is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)).ToUnixTimeSeconds() : null;
			return answer;
		}
	}
}
