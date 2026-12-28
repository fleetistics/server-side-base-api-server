using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CitizenManager
{
	/// <summary>
	/// Citizen Manager &gt; Report Form: the company's public form, for any signed-in user. Errors: 400 ValidationFailed with field errors,
	/// 404 ReportFormNotFound, 409 ReportFormChanged.
	/// </summary>
	public class CitizenReportFormController(ICitizenReportFormService forms) : AuthAPIController
	{
		private const string Route = "/api/citizen-manager/report-form";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(CitizenReportFormDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCitizenReportForm(CancellationToken cancellationToken) => Ok(await forms.GetAsync(CompanyId, cancellationToken));

		[HttpPut(Route)]
		[ProducesResponseType(typeof(CitizenReportFormDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveCitizenReportForm([FromBody] CitizenReportFormSaveDto body, CancellationToken cancellationToken) =>
			Answer(await forms.SaveAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPost(Route + "/link")]
		[ProducesResponseType(typeof(CitizenReportFormDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> NewCitizenReportLink([FromBody] CitizenReportLinkDto body, CancellationToken cancellationToken) =>
			Answer(await forms.NewLinkAsync(CompanyId, UserId, body, cancellationToken));

		private IActionResult Answer(ReportFormResult result) => result.Outcome switch
		{
			ReportFormOutcome.Done => Ok(result.Form),
			ReportFormOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", result.Errors!),
			ReportFormOutcome.NotFound => Fail(StatusCodes.Status404NotFound, "ReportFormNotFound", "The form has not been saved yet."),
			_ => Fail(StatusCodes.Status409Conflict, "ReportFormChanged", "Someone else changed the form."),
		};
	}
}
