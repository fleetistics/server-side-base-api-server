using api_server.CompanyBroadcasts;
using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyManagement
{
	/// <summary>
	/// Broadcasts to all employees of the caller's company (in-app only) and their history. Any member of the company may read and send; everything is scoped to the CompanyId of the token.
	/// The logic is in the mixed area CompanyBroadcasts (it writes this area's log and sends through Messages).
	/// </summary>
	public class BroadcastsController : AuthAPIController
	{
		public BroadcastsController(IBroadcastsService broadcasts)
		{
			mBroadcasts = broadcasts;
		}

		/// <summary>The company's newest 100 broadcasts (newest first) and how many colleagues the next one would reach. A caller in the public company gets 0 and an empty list.</summary>
		[HttpGet("/api/company/broadcasts")]
		[ProducesResponseType(typeof(BroadcastListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetBroadcasts(CancellationToken cancellationToken)
		{
			return Ok(await mBroadcasts.ListAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>
		/// Sends the text to every active colleague except the caller; nobody is emailed. Needs an <c>Idempotency-Key</c> header (a GUID): the same key answers the first result again, also for
		/// parallel requests. Order of the errors: 400 <c>ValidationFailed</c> (Message), 400 <c>IdempotencyKeyMissing</c> / <c>IdempotencyKeyInvalid</c>, 400 <c>NoRecipients</c>
		/// (the public company, or nobody else in the company).
		/// </summary>
		[Idempotent]
		[HttpPost("/api/company/broadcasts")]
		[ProducesResponseType(typeof(BroadcastDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> SendBroadcast([FromBody] BroadcastCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mBroadcasts.SendAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == BroadcastOutcome.Done
				? StatusCode(StatusCodes.Status201Created, result.Value)
				: Fail(StatusCodes.Status400BadRequest, nameof(BroadcastOutcome.NoRecipients), "There is no one else in your company to send it to.");
		}

		private readonly IBroadcastsService mBroadcasts;
	}
}
