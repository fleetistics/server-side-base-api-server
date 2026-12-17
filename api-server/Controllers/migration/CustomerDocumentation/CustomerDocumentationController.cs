using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CustomerDocumentation
{
	/// <summary>
	/// The guidance of the customer-visible portal screens (Support &amp; Training &gt; Documentation). Any signed-in user may read; only a caller whose company has level SiteOwner may save.
	/// The caller's company and user come from the token. Thin HTTP layer: rules live in <see cref="ICustomerDocumentationService"/>.
	/// Errors: 400 <c>ValidationFailed</c> (attributes, or item length / count in <c>errors</c> keyed Overview, Steps, Tips),
	/// 403 <c>SiteOwnerOnly</c>, 404 <c>PageNotFound</c>, 409 <c>ConcurrencyConflict</c> (version missing or stale, or a concurrent save).
	/// </summary>
	public class CustomerDocumentationController : AuthAPIController
	{
		public CustomerDocumentationController(ICustomerDocumentationService docs)
		{
			mDocs = docs;
		}

		/// <summary>Every customer-visible page with its guidance, by path, and <c>CanEdit</c> for the caller. Portal Admin and SiteOwner-level pages are never included.</summary>
		[HttpGet("/api/customer-documentation/pages")]
		[ProducesResponseType(typeof(CustomerDocumentationDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetPages(CancellationToken cancellationToken) =>
			Ok(await mDocs.ListAsync(CompanyId, cancellationToken));

		/// <summary>
		/// Creates or replaces the guidance of a page and returns it with its new <c>Version</c>. Replacing needs the <c>Version</c> last read.
		/// Errors: 400 <c>ValidationFailed</c>, 403 <c>SiteOwnerOnly</c>, 404 <c>PageNotFound</c>, 409 <c>ConcurrencyConflict</c>.
		/// </summary>
		[HttpPut("/api/customer-documentation/pages/{applicationPageId:int}")]
		[ProducesResponseType(typeof(CustomerPageDocDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutPage([FromRoute] int applicationPageId, [FromBody] UpsertCustomerPageDocDto body, CancellationToken cancellationToken)
		{
			var result = await mDocs.UpsertAsync(CompanyId, UserId, applicationPageId, body, cancellationToken);
			return result.Outcome == CustomerDocumentationOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(CustomerDocumentationResult<T> result) => result.Outcome switch
		{
			CustomerDocumentationOutcome.SiteOwnerOnly => Fail(StatusCodes.Status403Forbidden, nameof(CustomerDocumentationOutcome.SiteOwnerOnly), "Only the site owner can edit the documentation."),
			CustomerDocumentationOutcome.PageNotFound => Fail(StatusCodes.Status404NotFound, nameof(CustomerDocumentationOutcome.PageNotFound), "That page has no customer documentation."),
			CustomerDocumentationOutcome.ValidationFailed => FailFields(StatusCodes.Status400BadRequest, nameof(CustomerDocumentationOutcome.ValidationFailed), "Some of the guidance is too long or has too many items.", result.Errors ?? new Dictionary<string, string[]>()),
			CustomerDocumentationOutcome.ConcurrencyConflict => Fail(StatusCodes.Status409Conflict, nameof(CustomerDocumentationOutcome.ConcurrencyConflict), "Someone else changed this guidance. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private readonly ICustomerDocumentationService mDocs;
	}
}
