using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanySettings
{
	/// <summary>
	/// Company defaults (units, time zone, date format, business hours, tax rate) of the caller's current company. Any member of the company may
	/// read and write; who sees the Configuration page is decided by the menu rights. Errors: 400 <c>UnknownSetting</c>, 400 <c>InvalidSettingValue</c>
	/// (errors.Value has the reason), 400 <c>ValidationFailed</c> (name or value too long).
	/// </summary>
	public class CompanySettingsController : AuthAPIController
	{
		public CompanySettingsController(ICompanySettingsService companySettings)
		{
			mCompanySettings = companySettings;
		}

		/// <summary>The company's own rows only (not merged with the global defaults).</summary>
		[HttpGet("/api/companies/current/settings")]
		[ProducesResponseType(typeof(List<CompanySettingDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCompanySettings(CancellationToken cancellationToken)
		{
			return Ok(await mCompanySettings.GetAsync(CompanyId, cancellationToken));
		}

		/// <summary>Sets the company default; a null Value removes it. 200 with the stored value (Value absent after a removal). A repeat gives the same answer.</summary>
		[HttpPut("/api/companies/current/settings")]
		[ProducesResponseType(typeof(CompanySettingDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> PutCompanySetting([FromBody] CompanySettingPutDto request, CancellationToken cancellationToken)
		{
			var result = await mCompanySettings.PutAsync(CompanyId, request.Name, request.Value, cancellationToken);
			return result.Outcome == CompanySettingOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message);
		}

		private ObjectResult Failure(CompanySettingOutcome outcome, string? message) => outcome switch
		{
			CompanySettingOutcome.UnknownSetting => Fail(StatusCodes.Status400BadRequest, nameof(CompanySettingOutcome.UnknownSetting), message ?? "That setting does not exist."),
			CompanySettingOutcome.InvalidSettingValue => FailFields(StatusCodes.Status400BadRequest, nameof(CompanySettingOutcome.InvalidSettingValue),
				message ?? "The value is not valid.", new Dictionary<string, string[]> { [nameof(CompanySettingPutDto.Value)] = [message ?? "The value is not valid."] }),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly ICompanySettingsService mCompanySettings;
	}
}
