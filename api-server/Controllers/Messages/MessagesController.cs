using api_server.Controllers.Base;
using api_server.Controllers.Contacts.Services;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Messages
{
	/// <summary>
	/// Messaging: the messages the caller received and sent (to colleagues, groups and the contacts their company keeps), and their own
	/// star / read / archive state of each. Sending needs the caller's company (from the access token).
	/// </summary>
	public class MessagesController : AuthAPIController
	{
		public MessagesController(IUserMessagesService messages)
		{
			mMessages = messages;
		}

		/// <summary>The categories and priorities.</summary>
		[HttpGet("/api/messages/lookups")]
		[ProducesResponseType(typeof(UserMessageLookupsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLookups(CancellationToken cancellationToken) => Ok(await mMessages.GetLookupsAsync(cancellationToken));

		/// <summary>The caller's messages, received and sent, newest first (at most 500). The page groups them into Inbox, Sent, Starred and Archived.</summary>
		[HttpGet("/api/messages")]
		[ProducesResponseType(typeof(IReadOnlyList<UserMessageRowDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> List(CancellationToken cancellationToken) => Ok(await mMessages.ListAsync(UserId, cancellationToken));

		/// <summary>People and groups a message can be sent to, matching the text (their name or email). At most 20 of each.</summary>
		[HttpGet("/api/messages/recipients")]
		[ProducesResponseType(typeof(IReadOnlyList<MessageRecipientDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> FindRecipients([FromQuery] string? q, CancellationToken cancellationToken)
		{
			if (CompanyId is not int companyId) return Forbid();
			return Ok(await mMessages.FindRecipientsAsync(companyId, UserId, q, cancellationToken));
		}

		/// <summary>Sends a message to a person, a group or an email address (a colleague's or contact's). Everyone with an email address is emailed (a high priority goes out marked urgent); colleagues also read it in the app. Answers with the sender's copy.</summary>
		[HttpPost("/api/messages")]
		[ProducesResponseType(typeof(UserMessageRowDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> Send([FromBody] SendUserMessageDto request, CancellationToken cancellationToken)
		{
			if (CompanyId is not int companyId) return Forbid();
			var sent = await mMessages.SendAsync(companyId, UserId, request, emailEveryone: true, save: true, cancellationToken);
			if (sent.Outcome != ContactOutcome.Done) return Failure(sent.Outcome, sent.Message);
			var row = await mMessages.GetAsync(UserId, sent.Value!.MessageId, cancellationToken);
			return StatusCode(StatusCodes.Status201Created, row.Value);
		}

		/// <summary>Changes the caller's own state of a message: starred, read or unread, archived or brought back.</summary>
		[HttpPatch("/api/messages/{messageId:int}")]
		[ProducesResponseType(typeof(UserMessageRowDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> Patch(int messageId, [FromBody] PatchUserMessageDto request, CancellationToken cancellationToken)
		{
			var result = await mMessages.PatchAsync(UserId, messageId, request, cancellationToken);
			return result.Outcome == ContactOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message);
		}

		private ObjectResult Failure(ContactOutcome outcome, string? message) => outcome switch
		{
			ContactOutcome.NotFound => Problem(title: "Not Found", detail: message ?? "There is no such message.", statusCode: StatusCodes.Status404NotFound),
			ContactOutcome.Invalid => Problem(title: "Invalid input", detail: message, statusCode: StatusCodes.Status400BadRequest),
			ContactOutcome.NotAllowed => Problem(title: "Not allowed", detail: message, statusCode: StatusCodes.Status403Forbidden),
			_ => throw new InvalidOperationException("Unhandled outcome"),
		};

		private readonly IUserMessagesService mMessages;
	}
}
