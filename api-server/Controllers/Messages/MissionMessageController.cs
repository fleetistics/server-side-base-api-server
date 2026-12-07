using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Messages
{
	public class MissionMessageController : AuthAPIController
	{
		public MissionMessageController(IMissionMessageService missionMessage)
		{
			mMissionMessage = missionMessage;
		}

		/// <summary>Sends a message from the current user in the current company; ToUserId null broadcasts to the company.</summary>
		[HttpPost("/api/mission/messages")]
		[ProducesResponseType(typeof(UserMessageWithReadStatusDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> SendMessage([FromBody] SendMessageRequestData body, CancellationToken cancellationToken)
		{
			var message = await mMissionMessage.SendMessageAsync(UserId, CompanyId, body, cancellationToken);
			return Ok(message);
		}

		/// <summary>Marks the message as read by the current user. Idempotent.</summary>
		[HttpPost("/api/mission/messages/{messageId:int}/read")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> SetMessageReadStatus(int messageId, CancellationToken cancellationToken)
		{
			var found = await mMissionMessage.SetMessageReadStatusAsync(UserId, CompanyId, messageId, cancellationToken);
			if (!found)
			{
				return Fail(StatusCodes.Status404NotFound, "MessageNotFound", "Message not found.");
			}
			return NoContent();
		}

		private readonly IMissionMessageService mMissionMessage;
	}
}
