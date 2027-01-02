using api_server.Controllers.Base;
using api_server.Idempotency;
using db_model.FleetManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Expenses: the expenses of the caller's company, their approval and receipts. Any member of the company may read, write and approve; every query is scoped to
	/// the CompanyId of the token. Nothing is deleted. Errors: 400 <c>ValidationFailed</c>, <c>AssetNotFound</c>, <c>FileRejected</c> (on the field); 404
	/// <c>ExpenseNotFound</c>, <c>FileNotFound</c>, <c>FileMissing</c>; 409 <c>ExpenseChanged</c>, <c>ExpenseNotAwaiting</c>, <c>TooManyFiles</c>; 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	public class ExpensesController : AuthAPIController
	{
		/// <summary>A little over the largest file, so the service itself refuses one that is too large.</summary>
		private const long MaxRequestBytes = ExpenseLimits.FileBytes + 1024 * 1024;

		public ExpensesController(IExpensesService expenses, IExpenseFilesService files)
		{
			mExpenses = expenses;
			mFiles = files;
		}

		/// <summary>One page. Show: spent (not rejected), reimbursable (approved and reimbursable). Sort: date (default, newest first), expense, category, asset, by, total, status.</summary>
		[HttpGet("/api/fleet/expenses")]
		[ProducesResponseType(typeof(ExpensePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetExpenses([FromQuery] short? statusId, [FromQuery] string? search, [FromQuery] short? categoryId, [FromQuery] int? assetId,
			[FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? sort, [FromQuery] bool descending, [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
			CancellationToken cancellationToken = default, [FromQuery] string? show = null)
		{
			if (show is not (null or "spent" or "reimbursable")) return UnknownShow();
			var size = Math.Clamp(pageSize, 1, ExpenseLimits.PageSize);
			var query = new ExpenseQuery(statusId, search, categoryId, assetId, from, to, sort, descending, show);
			return Ok(await mExpenses.ListAsync(CompanyId, UserId, query, Math.Max(page, 1), size, cancellationToken));
		}

		/// <summary>The figures. This month and awaiting approval are of the whole company; the others follow the filters.</summary>
		[HttpGet("/api/fleet/expenses/summary")]
		[ProducesResponseType(typeof(ExpenseSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetExpenseSummary([FromQuery] string? search, [FromQuery] short? categoryId, [FromQuery] int? assetId, [FromQuery] DateOnly? from,
			[FromQuery] DateOnly? to, CancellationToken cancellationToken)
		{
			return Ok(await mExpenses.SummaryAsync(CompanyId, UserId, new ExpenseQuery(null, search, categoryId, assetId, from, to, null, false), cancellationToken));
		}

		/// <summary>All expenses matching the same filters and sort.</summary>
		[HttpGet("/api/fleet/expenses/export")]
		[ProducesResponseType(typeof(ExpenseExportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> ExportExpenses([FromQuery] short? statusId, [FromQuery] string? search, [FromQuery] short? categoryId, [FromQuery] int? assetId,
			[FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? sort, [FromQuery] bool descending, CancellationToken cancellationToken,
			[FromQuery] string? show = null)
		{
			if (show is not (null or "spent" or "reimbursable")) return UnknownShow();
			return Ok(await mExpenses.ExportAsync(CompanyId, UserId, new ExpenseQuery(statusId, search, categoryId, assetId, from, to, sort, descending, show), cancellationToken));
		}

		private IActionResult UnknownShow() =>
			FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", new Dictionary<string, string[]> { ["Show"] = ["There is no such filter."] });

		[HttpGet("/api/fleet/expenses/{id:int}")]
		[ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetExpense([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await mExpenses.GetAsync(CompanyId, UserId, id, cancellationToken));

		/// <summary>Logs an expense. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/expenses")]
		[Idempotent]
		[ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateExpense([FromBody] ExpenseCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mExpenses.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == ExpenseOutcome.Done ? Created($"/api/fleet/expenses/{result.Value!.Id}", result.Value) : Answer(result);
		}

		/// <summary>Changes the fields that are sent.</summary>
		[HttpPatch("/api/fleet/expenses/{id:int}")]
		[ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchExpense([FromRoute] int id, [FromBody] ExpensePatchDto body, CancellationToken cancellationToken) =>
			Answer(await mExpenses.PatchAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost("/api/fleet/expenses/{id:int}/approve")]
		[ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ApproveExpense([FromRoute] int id, [FromBody] ExpenseDecisionDto body, CancellationToken cancellationToken) =>
			Answer(await mExpenses.DecideAsync(CompanyId, UserId, id, true, body, cancellationToken));

		[HttpPost("/api/fleet/expenses/{id:int}/reject")]
		[ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RejectExpense([FromRoute] int id, [FromBody] ExpenseDecisionDto body, CancellationToken cancellationToken) =>
			Answer(await mExpenses.DecideAsync(CompanyId, UserId, id, false, body, cancellationToken));

		/// <summary>
		/// Adds one receipt. The request body is the file itself (application/octet-stream) and X-File-Name is its percent-encoded name. Needs an Idempotency-Key.
		/// </summary>
		[HttpPost("/api/fleet/expenses/{id:int}/files")]
		[Idempotent]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxRequestBytes)]
		[ProducesResponseType(typeof(ExpenseFileDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddExpenseFile([FromRoute] int id, [FromHeader(Name = "X-File-Name")] string? fileName, CancellationToken cancellationToken)
		{
			var name = fileName == null ? null : Uri.UnescapeDataString(fileName);
			var result = await mFiles.AddAsync(CompanyId, UserId, id, Request.Body, Request.ContentLength, name, cancellationToken);
			return result.Outcome == ExpenseFileOutcome.Done ? Created($"/api/fleet/expenses/{id}/files/{result.File!.Id}", result.File) : Failure(result.Outcome);
		}

		[HttpGet("/api/fleet/expenses/{id:int}/files/{fileId:int}")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetExpenseFile([FromRoute] int id, [FromRoute] int fileId, CancellationToken cancellationToken)
		{
			var result = await mFiles.OpenAsync(CompanyId, UserId, id, fileId, cancellationToken);
			if (result.Outcome != ExpenseFileOutcome.Done) return Failure(result.Outcome);
			Response.Headers["X-Content-Type-Options"] = "nosniff";
			Response.Headers["Cache-Control"] = "private";
			Response.Headers.Append("Vary", "Authorization");
			var file = result.File!;
			// A PDF is always a download.
			return file.KindId == IncidentFileKind.Pdf ? File(result.Content!, file.ContentType, file.Name) : File(result.Content!, file.ContentType);
		}

		private IActionResult Answer(ExpenseResult result) => result.Outcome switch
		{
			ExpenseOutcome.Done => Ok(result.Value),
			ExpenseOutcome.ExpenseNotFound => Fail(StatusCodes.Status404NotFound, nameof(ExpenseOutcome.ExpenseNotFound), "There is no such expense."),
			ExpenseOutcome.AssetNotFound => Field(nameof(ExpenseOutcome.AssetNotFound), "AssetIds", "That asset is not available."),
			ExpenseOutcome.Invalid => Field("ValidationFailed", result.Field!, result.Message!),
			ExpenseOutcome.ExpenseChanged => Fail(StatusCodes.Status409Conflict, nameof(ExpenseOutcome.ExpenseChanged), "Someone else changed this expense."),
			ExpenseOutcome.ExpenseNotAwaiting => Fail(StatusCodes.Status409Conflict, nameof(ExpenseOutcome.ExpenseNotAwaiting), "This expense is not awaiting approval."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private ObjectResult Field(string code, string field, string text) =>
			FailFields(StatusCodes.Status400BadRequest, code, text, new Dictionary<string, string[]> { [field] = [text] });

		private ObjectResult Failure(ExpenseFileOutcome outcome)
		{
			var code = outcome.ToString();
			return outcome switch
			{
				ExpenseFileOutcome.ExpenseNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such expense."),
				ExpenseFileOutcome.FileNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such file."),
				ExpenseFileOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, code, "File not available."),
				ExpenseFileOutcome.FileRejected => Field(code, "File", "Use a JPG, PNG or WebP picture or a PDF of at most 10 MB."),
				ExpenseFileOutcome.TooManyFiles => Fail(StatusCodes.Status409Conflict, code, $"An expense can have at most {ExpenseLimits.Files} files."),
				ExpenseFileOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IExpensesService mExpenses;
		private readonly IExpenseFilesService mFiles;
	}
}
