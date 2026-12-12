using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyManagement
{
	/// <summary>
	/// The canned messages (pre-written texts) of the caller's company, used by the Messaging composer and the broadcast dialog. Any member of the company may read and
	/// write; every query is scoped to the CompanyId of the token. A caller in the public company (a user with no company) reads empty lists and every write answers 400 <c>NoCompany</c>.
	/// Errors: 400 <c>ValidationFailed</c> (Title, Message), 400 <c>NoCompany</c>, 404 <c>CannedMessageNotFound</c>, 409 <c>CannedTitleTaken</c> (errors.Title), 409 <c>CannedMessageChanged</c>.
	/// </summary>
	public class CannedMessagesController : AuthAPIController
	{
		public CannedMessagesController(ICannedMessagesService cannedMessages)
		{
			mCannedMessages = cannedMessages;
		}

		/// <summary>The company's canned messages in creation order.</summary>
		[HttpGet("/api/company/canned-messages")]
		[ProducesResponseType(typeof(List<CannedMessageDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCannedMessages(CancellationToken cancellationToken)
		{
			return Ok(await mCannedMessages.ListAsync(CompanyId, cancellationToken));
		}

		/// <summary>Adds a canned message. The title is unique in the company, ignoring case.</summary>
		[HttpPost("/api/company/canned-messages")]
		[ProducesResponseType(typeof(CannedMessageDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateCannedMessage([FromBody] CannedMessageCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mCannedMessages.CreateAsync(CompanyId, body, cancellationToken);
			return result.Outcome == CompanyManagementOutcome.Done ? Created($"/api/company/canned-messages/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Message);
		}

		/// <summary>Changes the fields that are sent. 200 with the full row; an empty body changes nothing.</summary>
		[HttpPatch("/api/company/canned-messages/{id:int}")]
		[ProducesResponseType(typeof(CannedMessageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchCannedMessage([FromRoute] int id, [FromBody] CannedMessagePatchDto body, CancellationToken cancellationToken)
		{
			var result = await mCannedMessages.PatchAsync(CompanyId, id, body, cancellationToken);
			return result.Outcome == CompanyManagementOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message);
		}

		/// <summary>Deletes a canned message. A repeated delete answers 404.</summary>
		[HttpDelete("/api/company/canned-messages/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteCannedMessage([FromRoute] int id, CancellationToken cancellationToken)
		{
			var outcome = await mCannedMessages.DeleteAsync(CompanyId, id, cancellationToken);
			return outcome == CompanyManagementOutcome.Done ? NoContent() : Failure(outcome, null);
		}

		/// <summary>Adds the six suggested messages the company does not have yet (by title, ignoring case). 200 with how many were added and the full list; a second call adds none.</summary>
		[HttpPost("/api/company/canned-messages/suggested")]
		[ProducesResponseType(typeof(CannedMessageSuggestionsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> AddSuggestedCannedMessages(CancellationToken cancellationToken)
		{
			var result = await mCannedMessages.AddSuggestedAsync(CompanyId, cancellationToken);
			return result.Outcome == CompanyManagementOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message);
		}

		private ObjectResult Failure(CompanyManagementOutcome outcome, string? message) => outcome switch
		{
			CompanyManagementOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(CompanyManagementOutcome.NoCompany), message ?? "You are not in a company."),
			CompanyManagementOutcome.CannedMessageNotFound => Fail(StatusCodes.Status404NotFound, nameof(CompanyManagementOutcome.CannedMessageNotFound), message ?? "There is no such canned message."),
			CompanyManagementOutcome.CannedTitleTaken => FailFields(StatusCodes.Status409Conflict, nameof(CompanyManagementOutcome.CannedTitleTaken), message ?? "Another canned message has that title.",
				new Dictionary<string, string[]> { ["Title"] = [message ?? "Another canned message has that title."] }),
			CompanyManagementOutcome.CannedMessageChanged => Fail(StatusCodes.Status409Conflict, nameof(CompanyManagementOutcome.CannedMessageChanged), message ?? "Someone else changed this message. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly ICannedMessagesService mCannedMessages;
	}
}
