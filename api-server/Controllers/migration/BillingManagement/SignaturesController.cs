using api_server.Controllers.Base;
using api_server.Controllers.Join;
using api_server.Idempotency;
using db_model.ScheduledReports;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace api_server.BillingManagement
{
	/// <summary>
	/// Documents sent for signature. A document is read by every member of the sender's company and by the named signer while working in the company named on it; everyone else gets 404.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>DocumentNotFound</c>, <c>FileMissing</c>; 409 <c>FileChanged</c>, <c>ContentChanged</c>, <c>DocumentSigned</c>, <c>DocumentDeclined</c>,
	/// <c>DocumentWithdrawn</c>, <c>DocumentClosed</c>, <c>NotSigner</c>, <c>SignerUnavailable</c>, <c>NotOpened</c>, <c>ConsentChanged</c>, <c>ReminderTooSoon</c>, <c>NotSigned</c>; 503 <c>FileStorageUnavailable</c>, <c>EmailNotAvailable</c>.
	/// </summary>
	public class SignaturesController(ISignaturesService signatures, IOptions<JoinOptions> portal, IConfiguration configuration) : AuthAPIController
	{
		private const string Route = "/api/billing/signatures";
		private const int MaxPdfRequestBytes = 11 * 1024 * 1024;

		[HttpGet(Route + "/signers")]
		[ProducesResponseType(typeof(List<SignatureSignerDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSignatureSigners([FromQuery] string? search, CancellationToken cancellationToken) => Ok(await signatures.SignersAsync(CompanyId, UserId, search, cancellationToken));

		[HttpPost(Route)]
		[Idempotent]
		[Consumes("multipart/form-data")]
		[RequestSizeLimit(MaxPdfRequestBytes)]
		[RequestFormLimits(MultipartBodyLengthLimit = MaxPdfRequestBytes)]
		[ProducesResponseType(typeof(SignatureSentDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> SendSignatureDocument([FromForm] SignatureSendRequest request, CancellationToken cancellationToken)
		{
			var result = await signatures.SendAsync(CompanyId, UserId, request, PortalUrl(), cancellationToken);
			return result.Outcome == SignatureOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result.Outcome, result.Errors, result.Message);
		}

		[HttpGet(Route)]
		[ProducesResponseType(typeof(SignatureListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetSignatureDocuments([FromQuery] SignatureQuery query, CancellationToken cancellationToken) => Answer(await signatures.ListAsync(CompanyId, UserId, query, cancellationToken));

		[HttpGet(Route + "/{id:int}")]
		[ProducesResponseType(typeof(SignatureDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSignatureDocument([FromRoute] int id, CancellationToken cancellationToken) => Answer(await signatures.GetAsync(CompanyId, UserId, id, cancellationToken));

		[HttpGet(Route + "/{id:int}/file")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetSignatureFile([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await signatures.OpenFileAsync(CompanyId, UserId, id, cancellationToken);
			if (result.Outcome != SignatureOutcome.Done) return Failure(result.Outcome, result.Errors, result.Message);
			Response.Headers.XContentTypeOptions = "nosniff";
			Response.Headers.CacheControl = "private, no-store";
			return File(result.Value!.Content, "application/pdf", result.Value.Name);
		}

		[HttpPost(Route + "/{id:int}/sign")]
		[ProducesResponseType(typeof(SignatureDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> SignSignatureDocument([FromRoute] int id, [FromBody] SignatureSignDto body, CancellationToken cancellationToken) =>
			Answer(await signatures.SignAsync(CompanyId, UserId, id, body, HttpContext.Connection.RemoteIpAddress?.ToString(), PortalUrl(), cancellationToken));

		[HttpPost(Route + "/{id:int}/decline")]
		[ProducesResponseType(typeof(SignatureDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeclineSignatureDocument([FromRoute] int id, [FromBody] SignatureDeclineDto body, CancellationToken cancellationToken) =>
			Answer(await signatures.DeclineAsync(CompanyId, UserId, id, body, PortalUrl(), cancellationToken));

		[HttpPost(Route + "/{id:int}/withdraw")]
		[ProducesResponseType(typeof(SignatureDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> WithdrawSignatureDocument([FromRoute] int id, CancellationToken cancellationToken) => Answer(await signatures.WithdrawAsync(CompanyId, UserId, id, cancellationToken));

		[HttpPost(Route + "/{id:int}/remind")]
		[ProducesResponseType(typeof(SignatureDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> RemindSignatureSigner([FromRoute] int id, CancellationToken cancellationToken) => Answer(await signatures.RemindAsync(CompanyId, UserId, id, PortalUrl(), cancellationToken));

		[HttpGet(Route + "/{id:int}/record")]
		[ProducesResponseType(typeof(SignatureRecordDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> GetSignatureRecord([FromRoute] int id, CancellationToken cancellationToken) => Answer(await signatures.RecordAsync(CompanyId, UserId, id, cancellationToken));

		private IActionResult Answer<T>(SignatureResult<T> result) => result.Outcome == SignatureOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Message);

		private ObjectResult Failure(SignatureOutcome outcome, Dictionary<string, string[]>? errors, string? message)
		{
			if (outcome == SignatureOutcome.Invalid) return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", errors!);
			var (status, text) = outcome switch
			{
				SignatureOutcome.DocumentNotFound => (StatusCodes.Status404NotFound, "There is no such document."),
				SignatureOutcome.FileMissing => (StatusCodes.Status404NotFound, "File not available."),
				SignatureOutcome.FileChanged => (StatusCodes.Status409Conflict, "This file doesn't match what was sent. Don't use it."),
				SignatureOutcome.ContentChanged => (StatusCodes.Status409Conflict, "The stored record no longer matches its check value."),
				SignatureOutcome.DocumentSigned => (StatusCodes.Status409Conflict, "This document is already signed."),
				SignatureOutcome.DocumentDeclined => (StatusCodes.Status409Conflict, "This document was declined."),
				SignatureOutcome.DocumentWithdrawn => (StatusCodes.Status409Conflict, "This document was withdrawn."),
				SignatureOutcome.DocumentClosed => (StatusCodes.Status409Conflict, message!),
				SignatureOutcome.NotSigner => (StatusCodes.Status409Conflict, "Only the named signer can do this."),
				SignatureOutcome.SignerUnavailable => (StatusCodes.Status409Conflict, "This person can no longer sign. Withdraw the document."),
				SignatureOutcome.NotOpened => (StatusCodes.Status409Conflict, "Open the document before you sign it."),
				SignatureOutcome.ConsentChanged => (StatusCodes.Status409Conflict, "The consent text changed. Read it again."),
				SignatureOutcome.ReminderTooSoon => (StatusCodes.Status409Conflict, message!),
				SignatureOutcome.NotSigned => (StatusCodes.Status409Conflict, "Only a signed document has a record."),
				SignatureOutcome.FileStorageUnavailable => (StatusCodes.Status503ServiceUnavailable, "Files are not available right now."),
				SignatureOutcome.EmailNotAvailable => (StatusCodes.Status503ServiceUnavailable, "Email is not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
			return Fail(status, outcome.ToString(), text);
		}

		/// <summary>The configured address of the portal, or the caller's origin when the API's own CORS list allows it.</summary>
		private string? PortalUrl()
		{
			var url = portal.Value.PortalBaseUrl;
			if (string.IsNullOrWhiteSpace(url))
			{
				var origin = Request.Headers.Origin.FirstOrDefault()?.TrimEnd('/');
				var allowed = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
				url = origin != null && allowed.Any(o => o.Trim().TrimEnd('/') == origin) ? origin : null;
			}
			url = url?.Trim().TrimEnd('/');
			return url is { Length: > 0 and <= ScheduledReportLimits.Url } && Uri.TryCreate(url, UriKind.Absolute, out var uri)
				&& (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? url : null;
		}
	}
}
