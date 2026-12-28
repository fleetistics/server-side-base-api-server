using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The terms a company's customers agree to. Versions are only added: nothing changes or deletes one. The list is the caller's own company's; a single version is also read by
	/// the buyer company of a quote that goes with it.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>TermsNotFound</c>, <c>FileNotFound</c>, <c>FileMissing</c>; 409 <c>VersionTaken</c>, <c>TermsChanged</c>; 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	public class TermsController : AuthAPIController
	{
		private const int MaxPdfRequestBytes = 11 * 1024 * 1024;

		public TermsController(ITermsService terms)
		{
			mTerms = terms;
		}

		[HttpGet("/api/billing/terms")]
		[ProducesResponseType(typeof(List<TermsVersionRowDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetTermsVersions(CancellationToken cancellationToken) => Ok(await mTerms.ListAsync(CompanyId, cancellationToken));

		[HttpGet("/api/billing/terms/{id:int}")]
		[ProducesResponseType(typeof(TermsVersionDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> GetTermsVersion([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mTerms.GetAsync(CompanyId, id, cancellationToken);
			return result.Outcome == TermsOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Version);
		}

		[HttpGet("/api/billing/terms/{id:int}/file")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetTermsFile([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mTerms.OpenFileAsync(CompanyId, id, cancellationToken);
			if (result.Outcome != TermsOutcome.Done) return Failure(result.Outcome, result.Errors, result.Version);
			Response.Headers.XContentTypeOptions = "nosniff";
			Response.Headers.CacheControl = "private, no-store";
			return File(result.Value!.Content, "application/pdf", result.Value.Name);
		}

		[HttpPost("/api/billing/terms/text")]
		[Idempotent]
		[ProducesResponseType(typeof(TermsVersionRowDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AddTermsText([FromBody] TermsTextCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mTerms.AddTextAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == TermsOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result.Outcome, result.Errors, result.Version);
		}

		[HttpPost("/api/billing/terms/pdf")]
		[Idempotent]
		[Consumes("multipart/form-data")]
		[RequestSizeLimit(MaxPdfRequestBytes)]
		[RequestFormLimits(MultipartBodyLengthLimit = MaxPdfRequestBytes)]
		[ProducesResponseType(typeof(TermsVersionRowDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> AddTermsPdf([FromForm] TermsPdfCreateRequest request, CancellationToken cancellationToken)
		{
			var result = await mTerms.AddPdfAsync(CompanyId, UserId, request, cancellationToken);
			return result.Outcome == TermsOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result.Outcome, result.Errors, result.Version);
		}

		private ObjectResult Failure(TermsOutcome outcome, Dictionary<string, string[]>? errors, string? version) => outcome switch
		{
			TermsOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", errors!),
			TermsOutcome.TermsNotFound => Fail(StatusCodes.Status404NotFound, nameof(TermsOutcome.TermsNotFound), "That version does not exist."),
			TermsOutcome.FileNotFound => Fail(StatusCodes.Status404NotFound, nameof(TermsOutcome.FileNotFound), "This version has no file."),
			TermsOutcome.FileMissing => Fail(StatusCodes.Status404NotFound, nameof(TermsOutcome.FileMissing), "File not available."),
			TermsOutcome.VersionTaken => FailFields(StatusCodes.Status409Conflict, nameof(TermsOutcome.VersionTaken), TermsRules.VersionTaken(version!),
				new Dictionary<string, string[]> { ["Version"] = [TermsRules.VersionTaken(version!)] }),
			TermsOutcome.TermsChanged => Fail(StatusCodes.Status409Conflict, nameof(TermsOutcome.TermsChanged), "This file doesn't match the version it was saved as. Don't use it."),
			TermsOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, nameof(TermsOutcome.FileStorageUnavailable), "Files are not available right now."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly ITermsService mTerms;
	}
}
