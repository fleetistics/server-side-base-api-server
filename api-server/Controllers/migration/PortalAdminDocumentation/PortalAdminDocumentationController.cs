using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.PortalAdminDocumentation
{
	/// <summary>
	/// The authored guidance of the Portal Admin screens (Portal Admin &gt; Documentation). Only a caller whose company has level SiteOwner may call, reads included.
	/// The caller's company and user come from the token. Thin HTTP layer: rules live in <see cref="IPortalAdminDocumentationService"/>.
	/// Errors: 400 <c>ValidationFailed</c> (attributes, or item length / count in <c>errors</c> keyed Overview, Capabilities, Steps),
	/// 403 <c>SiteOwnerOnly</c>, 404 <c>PageNotFound</c>, 409 <c>ConcurrencyConflict</c> (version missing or stale, or a concurrent save).
	/// </summary>
	public class PortalAdminDocumentationController : AuthAPIController
	{
		public PortalAdminDocumentationController(IPortalAdminDocumentationService docs)
		{
			mDocs = docs;
		}

		/// <summary>Every Portal Admin page with its guidance, by path. Pages without guidance have <c>HasDoc</c> false and empty lists. Errors: 403 <c>SiteOwnerOnly</c>.</summary>
		[HttpGet("/api/portal-admin-documentation/pages")]
		[ProducesResponseType(typeof(PortalAdminPageDocDto[]), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetPages(CancellationToken cancellationToken)
		{
			var result = await mDocs.ListAsync(CompanyId, cancellationToken);
			return result.Outcome == PortalAdminDocumentationOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>
		/// Creates or replaces the guidance of a page and returns it with its new <c>Version</c>. Replacing needs the <c>Version</c> last read.
		/// Errors: 400 <c>ValidationFailed</c>, 403 <c>SiteOwnerOnly</c>, 404 <c>PageNotFound</c>, 409 <c>ConcurrencyConflict</c>.
		/// </summary>
		[HttpPut("/api/portal-admin-documentation/pages/{applicationPageId:int}")]
		[ProducesResponseType(typeof(PortalAdminPageDocDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutPage([FromRoute] int applicationPageId, [FromBody] UpsertPortalAdminPageDocDto body, CancellationToken cancellationToken)
		{
			var result = await mDocs.UpsertAsync(CompanyId, UserId, applicationPageId, body, cancellationToken);
			return result.Outcome == PortalAdminDocumentationOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(PortalAdminDocumentationResult<T> result) => result.Outcome switch
		{
			PortalAdminDocumentationOutcome.SiteOwnerOnly => Fail(StatusCodes.Status403Forbidden, nameof(PortalAdminDocumentationOutcome.SiteOwnerOnly), "Only the site owner can use the documentation."),
			PortalAdminDocumentationOutcome.PageNotFound => Fail(StatusCodes.Status404NotFound, nameof(PortalAdminDocumentationOutcome.PageNotFound), "That page is not a Portal Admin screen."),
			PortalAdminDocumentationOutcome.ValidationFailed => FailFields(StatusCodes.Status400BadRequest, nameof(PortalAdminDocumentationOutcome.ValidationFailed), "Some of the guidance is too long or has too many items.", result.Errors ?? new Dictionary<string, string[]>()),
			PortalAdminDocumentationOutcome.ConcurrencyConflict => Fail(StatusCodes.Status409Conflict, nameof(PortalAdminDocumentationOutcome.ConcurrencyConflict), "Someone else changed this guidance. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private readonly IPortalAdminDocumentationService mDocs;
	}
}
