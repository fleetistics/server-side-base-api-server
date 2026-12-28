using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Notifications
{
	/// <summary>
	/// The reminder templates of the caller's company: any signed-in user. Errors: 400 ValidationFailed, 404 TemplateNotFound, 409 TemplateChanged or
	/// NameInUse.
	/// </summary>
	public class ReminderTemplatesController(IReminderTemplatesService templates) : AuthAPIController
	{
		private const string Route = "/api/reminder-templates";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(List<ReminderTemplateDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetReminderTemplates(CancellationToken cancellationToken) => Ok(await templates.ListAsync(CompanyId, cancellationToken));

		[HttpPost(Route)]
		[Idempotent]
		[ProducesResponseType(typeof(ReminderTemplateDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateReminderTemplate([FromBody] ReminderTemplateSaveDto body, CancellationToken cancellationToken)
		{
			var result = await templates.SaveAsync(CompanyId, UserId, null, body, cancellationToken);
			return result.Outcome == ReminderTemplateOutcome.Done ? Created($"{Route}/{result.Template!.Id}", result.Template) : Failure(result);
		}

		[HttpPut(Route + "/{id:int}")]
		[ProducesResponseType(typeof(ReminderTemplateDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateReminderTemplate([FromRoute] int id, [FromBody] ReminderTemplateSaveDto body, CancellationToken cancellationToken)
		{
			var result = await templates.SaveAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == ReminderTemplateOutcome.Done ? Ok(result.Template) : Failure(result);
		}

		[HttpDelete(Route + "/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		public async Task<IActionResult> DeleteReminderTemplate([FromRoute] int id, CancellationToken cancellationToken)
		{
			await templates.DeleteAsync(CompanyId, id, cancellationToken);
			return NoContent();
		}

		private ObjectResult Failure(ReminderTemplateResult result) => result.Outcome switch
		{
			ReminderTemplateOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", result.Errors!),
			ReminderTemplateOutcome.TemplateNotFound => Fail(StatusCodes.Status404NotFound, nameof(ReminderTemplateOutcome.TemplateNotFound), "This template no longer exists."),
			ReminderTemplateOutcome.TemplateChanged => Fail(StatusCodes.Status409Conflict, nameof(ReminderTemplateOutcome.TemplateChanged),
				"Somebody else changed this template. Close it and open it again."),
			_ => FailFields(StatusCodes.Status409Conflict, nameof(ReminderTemplateOutcome.NameInUse), "A template with this name already exists.",
				new Dictionary<string, string[]> { ["Name"] = ["A template with this name already exists."] }),
		};
	}
}
