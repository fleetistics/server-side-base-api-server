using api_server.AiCore;
using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.AiBart
{
	/// <summary>
	/// Ask Bart, the portal's help chat. Any signed-in user asks and rates their own answers; the AI Query Log (<c>/api/bart/admin/*</c>) and corrections are for Fleetistics staff
	/// (members of <c>Ai:StaffCompanyId</c>): 403 <c>StaffOnly</c> otherwise. This is one of the deliberate exceptions to "no role checks in endpoints".
	/// Errors: 400 <c>InvalidQuestion</c>, 400 <c>InvalidRating</c>, 404 <c>NotFound</c>.
	/// </summary>
	public class BartController : AuthAPIController
	{
		public BartController(IBartService bart, IAiAccessService access)
		{
			mBart = bart;
			mAccess = access;
		}

		/// <summary>Asks Bart a question. Always answers: when the AI model is off or fails, the built-in answers are used.</summary>
		[HttpPost("/api/bart/ask")]
		[ProducesResponseType(typeof(BartAskResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> Ask([FromBody] BartAskDto request, CancellationToken cancellationToken)
		{
			var result = await mBart.AskAsync(UserId, CompanyId, request, cancellationToken);
			return result.Outcome == BartOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Thumbs up or down on the caller's own answer; the same value again clears it.</summary>
		[HttpPost("/api/bart/log/{entryId:long}/rate")]
		[ProducesResponseType(typeof(BartRatingDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> Rate(long entryId, [FromBody] BartRateDto request, CancellationToken cancellationToken)
		{
			var result = await mBart.RateAsync(UserId, entryId, request.Value, cancellationToken);
			return result.Outcome == BartOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Records a chat button that is not a question (the case, call-back and call buttons are stubs for now: they only leave this trace).</summary>
		[HttpPost("/api/bart/action")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		public async Task<IActionResult> LogAction([FromBody] BartActionDto request, CancellationToken cancellationToken)
		{
			await mBart.LogActionAsync(UserId, CompanyId, request, cancellationToken);
			return NoContent();
		}

		/// <summary>AI Query Log (staff): newest first; <c>q</c> searches questions, answers, corrections, user and company; <c>rating</c> is up or down.</summary>
		[HttpGet("/api/bart/admin/log")]
		[ProducesResponseType(typeof(BartLogPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLog([FromQuery] string? q, [FromQuery] string? rating, [FromQuery] int offset = 0, [FromQuery] int limit = 20, CancellationToken cancellationToken = default) =>
			await StaffOnlyAsync(async () => Ok(await mBart.GetLogAsync(q, rating, offset, limit, cancellationToken)), cancellationToken);

		[HttpGet("/api/bart/admin/stats")]
		[ProducesResponseType(typeof(BartStatsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStats(CancellationToken cancellationToken) =>
			await StaffOnlyAsync(async () => Ok(await mBart.GetStatsAsync(cancellationToken)), cancellationToken);

		/// <summary>The figures of one user of the log (staff).</summary>
		[HttpGet("/api/bart/admin/users/{userId:int}")]
		[ProducesResponseType(typeof(BartUserDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetUser(int userId, CancellationToken cancellationToken) =>
			await StaffOnlyAsync(async () =>
			{
				var result = await mBart.GetUserAsync(CompanyId, userId, cancellationToken);
				return result.Outcome == BartOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
			}, cancellationToken);

		/// <summary>The corrections Bart uses as verified answers.</summary>
		[HttpGet("/api/bart/admin/training")]
		[ProducesResponseType(typeof(List<BartLogRowDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetTraining(CancellationToken cancellationToken) =>
			await StaffOnlyAsync(async () => Ok(await mBart.GetTrainingAsync(cancellationToken)), cancellationToken);

		[HttpGet("/api/bart/admin/conversation/{conversationId}")]
		[ProducesResponseType(typeof(List<BartLogRowDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetConversation(string conversationId, CancellationToken cancellationToken) =>
			await StaffOnlyAsync(async () => Ok(await mBart.GetConversationAsync(conversationId, cancellationToken)), cancellationToken);

		/// <summary>Sets, changes or removes (empty text) the correction on an entry. 204; a repeat gives the same answer.</summary>
		[HttpPut("/api/bart/admin/log/{entryId:long}/correction")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		public async Task<IActionResult> PutCorrection(long entryId, [FromBody] BartCorrectionPutDto request, CancellationToken cancellationToken) =>
			await StaffOnlyAsync(async () =>
			{
				var outcome = await mBart.SetCorrectionAsync(UserId, entryId, request, cancellationToken);
				return outcome == BartOutcome.Done ? NoContent() : Failure(outcome);
			}, cancellationToken);

		private async Task<IActionResult> StaffOnlyAsync(Func<Task<IActionResult>> action, CancellationToken cancellationToken) =>
			await mAccess.IsStaffAsync(UserId, cancellationToken) ? await action() : Fail(StatusCodes.Status403Forbidden, "StaffOnly", "Only Fleetistics staff can use the AI Query Log.");

		private ObjectResult Failure(BartOutcome outcome) => outcome switch
		{
			BartOutcome.InvalidQuestion => FailFields(StatusCodes.Status400BadRequest, nameof(BartOutcome.InvalidQuestion), "Type a question.", new Dictionary<string, string[]> { [nameof(BartAskDto.Question)] = ["Type a question."] }),
			BartOutcome.InvalidRating => FailFields(StatusCodes.Status400BadRequest, nameof(BartOutcome.InvalidRating), "The rating must be up or down.", new Dictionary<string, string[]> { [nameof(BartRateDto.Value)] = ["The rating must be up or down."] }),
			BartOutcome.NotFound => Fail(StatusCodes.Status404NotFound, nameof(BartOutcome.NotFound), "That entry does not exist."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IBartService mBart;
		private readonly IAiAccessService mAccess;
	}
}
