using exs.Database.Commons.Interfaces;
using api_server.Notifications;
using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.FleetManagement;
using db_model.SupportCases;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SupportCases
{
	/// <summary>
	/// The support cases of the caller's company with Fleetistics. Any member may call; a case or file of another company answers like one that does not exist.
	/// Nothing is deleted and nothing is sent. Errors: 400 <c>ValidationFailed</c> (on the fields), <c>FileRejected</c>; 404 <c>CaseNotFound</c>,
	/// <c>FileNotFound</c>, <c>FileMissing</c>; 409 <c>CaseClosed</c>, <c>CaseChanged</c> (with <c>currentStatusId</c> and <c>changedBy</c>), <c>TooManyFiles</c>;
	/// 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	public class SupportCasesController : AuthAPIController
	{
		private const long MaxFileRequestBytes = SupportCaseLimits.FileBytes + 1024 * 1024;

		public SupportCasesController(ISupportCasesService cases, ISupportCaseWriteService writes, ISupportCaseFilesService files)
		{
			mCases = cases;
			mWrites = writes;
			mFiles = files;
		}

		/// <summary>Twenty cases. Role: any, created or assigned. Sort: updated (default, newest first), number, title, category, priority, status, createdBy, assignedTo.</summary>
		[HttpGet("/api/support-cases")]
		[ProducesResponseType(typeof(SupportCasePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSupportCases([FromQuery] string? search, [FromQuery] string? person, [FromQuery] string? role, [FromQuery] short? statusId,
			[FromQuery] short? priorityId, [FromQuery] string? sort, [FromQuery] bool descending, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await mCases.ListAsync(CompanyId, new SupportCaseQuery(search, person, role, statusId, priorityId, sort, descending), Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet("/api/support-cases/summary")]
		[ProducesResponseType(typeof(SupportCaseSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSupportCaseSummary(CancellationToken cancellationToken) => Ok(await mCases.SummaryAsync(CompanyId, cancellationToken));

		[HttpGet("/api/support-cases/defaults")]
		[ProducesResponseType(typeof(SupportCaseDefaultsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSupportCaseDefaults(CancellationToken cancellationToken) => Ok(await mCases.DefaultsAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/support-cases/{number:int}")]
		[ProducesResponseType(typeof(SupportCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSupportCase([FromRoute] int number, CancellationToken cancellationToken) => await CaseAsync(number, cancellationToken);

		/// <summary>A new case. The same RequestKey again gives the case already made.</summary>
		[HttpPost("/api/support-cases")]
		[ProducesResponseType(typeof(SupportCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateSupportCase([FromBody] SupportCaseCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mWrites.CreateAsync(CompanyId, UserId, body, cancellationToken, PortalAddress.Of(HttpContext));
			return result.Outcome == SupportCaseOutcome.Done ? await CaseAsync(result.Number, cancellationToken) : Answer(result);
		}

		[HttpPost("/api/support-cases/{number:int}/messages")]
		[ProducesResponseType(typeof(SupportCaseMessageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AddSupportCaseMessage([FromRoute] int number, [FromBody] SupportCaseMessageCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mWrites.AddMessageAsync(CompanyId, UserId, number, body, false, cancellationToken);
			return result.Outcome == SupportCaseOutcome.Done ? Ok(result.Message) : Answer(result);
		}

		[HttpPost("/api/support-cases/{number:int}/close")]
		[ProducesResponseType(typeof(SupportCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CloseSupportCase([FromRoute] int number, [FromBody] SupportCaseStatusDto body, CancellationToken cancellationToken)
		{
			var result = await mWrites.CloseAsync(CompanyId, UserId, number, body, cancellationToken);
			return result.Outcome == SupportCaseOutcome.Done ? await CaseAsync(number, cancellationToken) : Answer(result);
		}

		[HttpPost("/api/support-cases/{number:int}/reopen")]
		[ProducesResponseType(typeof(SupportCaseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReopenSupportCase([FromRoute] int number, [FromBody] SupportCaseStatusDto body, CancellationToken cancellationToken)
		{
			var result = await mWrites.ReopenAsync(CompanyId, UserId, number, body, cancellationToken);
			return result.Outcome == SupportCaseOutcome.Done ? await CaseAsync(number, cancellationToken) : Answer(result);
		}

		/// <summary>Adds one file. The request body is the file itself (application/octet-stream) and X-File-Name is its percent-encoded name. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/support-cases/{number:int}/files")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxFileRequestBytes)]
		[ProducesResponseType(typeof(SupportCaseFileDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddSupportCaseFile([FromRoute] int number, [FromHeader(Name = "X-File-Name")] string? fileName, CancellationToken cancellationToken)
		{
			var name = fileName == null ? null : Uri.UnescapeDataString(fileName);
			var result = await mFiles.AddAsync(CompanyId, UserId, number, Request.Body, Request.ContentLength, name, cancellationToken);
			return result.Outcome == SupportCaseFileOutcome.Done ? Created($"/api/support-cases/{number}/files/{result.File!.Id}", result.File) : Failure(result.Outcome);
		}

		[HttpGet("/api/support-cases/{number:int}/files/{fileId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetSupportCaseFile([FromRoute] int number, [FromRoute] int fileId, CancellationToken cancellationToken)
		{
			var result = await mFiles.OpenAsync(CompanyId, number, fileId, cancellationToken);
			if (result.Outcome != SupportCaseFileOutcome.Done) return Failure(result.Outcome);
			Response.Headers.XContentTypeOptions = "nosniff";
			Response.Headers.CacheControl = "private, no-store";
			var file = result.File!;
			// A PDF is always a download.
			return file.KindId == IncidentFileKind.Pdf ? File(result.Content!, file.ContentType, file.Name) : File(result.Content!, file.ContentType);
		}

		/// <summary>Turns the reminder of a case on or off and sets its text. 409 CaseClosed or ReminderChanged.</summary>
		[HttpPut("/api/support-cases/{number:int}/reminder")]
		[ProducesResponseType(typeof(CaseReminderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveSupportCaseReminder([FromRoute] int number, [FromBody] CaseReminderSaveDto body, [FromServices] IRepository repository,
			[FromServices] TimeProvider time, CancellationToken cancellationToken)
		{
			var result = await CaseReminderStore.SaveAsync(repository, CompanyId, UserId, number, body, PortalAddress.Of(HttpContext), time, cancellationToken);
			return result.Outcome switch
			{
				CaseReminderOutcome.Done => Ok(result.Reminder),
				CaseReminderOutcome.CaseNotFound => Fail(StatusCodes.Status404NotFound, nameof(CaseReminderOutcome.CaseNotFound), "There is no such case."),
				CaseReminderOutcome.CaseClosed => Fail(StatusCodes.Status409Conflict, nameof(CaseReminderOutcome.CaseClosed), "This case is closed. Reopen it first."),
				CaseReminderOutcome.ReminderChanged => Fail(StatusCodes.Status409Conflict, nameof(CaseReminderOutcome.ReminderChanged),
					"Somebody else changed this reminder. Load the case again, then make your changes."),
				_ => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", result.Errors!.Values.First()[0], result.Errors),
			};
		}

		private async Task<IActionResult> CaseAsync(int number, CancellationToken cancellationToken)
		{
			var item = await mCases.ReadAsync(CompanyId, number, cancellationToken);
			return item == null ? Answer(new(SupportCaseOutcome.CaseNotFound)) : Ok(item);
		}

		private ObjectResult Answer(SupportCaseResult result)
		{
			var code = result.Outcome.ToString();
			switch (result.Outcome)
			{
				case SupportCaseOutcome.CaseNotFound: return Fail(StatusCodes.Status404NotFound, code, "There is no such case.");
				case SupportCaseOutcome.Invalid:
					return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", result.Errors!.Values.First()[0], result.Errors);
				case SupportCaseOutcome.CaseClosed: return Fail(StatusCodes.Status409Conflict, code, ClosedText);
				case SupportCaseOutcome.CaseChanged:
					var changed = Fail(StatusCodes.Status409Conflict, code, "The case was changed in the meantime.");
					var problem = (ProblemDetails)changed.Value!;
					problem.Extensions["currentStatusId"] = result.CurrentStatusId;
					problem.Extensions["changedBy"] = result.ChangedBy;
					return changed;
				default: throw new InvalidOperationException($"Unhandled outcome {result.Outcome}");
			}
		}

		private ObjectResult Failure(SupportCaseFileOutcome outcome)
		{
			var code = outcome.ToString();
			return outcome switch
			{
				SupportCaseFileOutcome.CaseNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such case."),
				SupportCaseFileOutcome.CaseClosed => Fail(StatusCodes.Status409Conflict, code, ClosedText),
				SupportCaseFileOutcome.FileNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such file."),
				SupportCaseFileOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, code, "File not available."),
				SupportCaseFileOutcome.FileRejected => FailFields(StatusCodes.Status400BadRequest, code, RejectedText,
					new Dictionary<string, string[]> { ["File"] = [RejectedText] }),
				SupportCaseFileOutcome.TooManyFiles => Fail(StatusCodes.Status409Conflict, code, $"A case can have at most {SupportCaseLimits.Files} files."),
				SupportCaseFileOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private const string ClosedText = "This case is closed. Reopen it to reply.";
		private const string RejectedText = "Use a JPG, PNG or WebP picture or a PDF of at most 10 MB.";

		private readonly ISupportCasesService mCases;
		private readonly ISupportCaseWriteService mWrites;
		private readonly ISupportCaseFilesService mFiles;
	}
}
