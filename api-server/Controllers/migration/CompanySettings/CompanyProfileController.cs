using api_server.Controllers.Base;
using db_model.FormBuilder;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanySettings
{
	/// <summary>
	/// The logo of the caller's company and the head of printed documents. Any member may read and write, as for the company settings. Errors: 400
	/// <c>FileRejected</c>; 404 <c>DocumentNotFound</c>; 409 <c>LogoChanged</c>; 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	public class CompanyProfileController(ICompanyProfileService profile) : AuthAPIController
	{
		private const string Logo = "/api/companies/current/logo";
		/// <summary>A little over the largest logo, so the service itself refuses one that is too large.</summary>
		private const long MaxRequestBytes = FormLimits.LogoBytes + 1024 * 1024;

		[HttpGet(Logo)]
		[ProducesResponseType(typeof(CompanyLogoDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCompanyLogo(CancellationToken cancellationToken) => Ok(await profile.LogoAsync(CompanyId, cancellationToken));

		/// <summary>Adds or replaces the logo. The request body is the file itself (application/octet-stream).</summary>
		[HttpPut(Logo)]
		[Consumes("application/octet-stream")]
		[RequestSizeLimit(MaxRequestBytes)]
		[ProducesResponseType(typeof(CompanyLogoDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> PutCompanyLogo(CancellationToken cancellationToken)
		{
			var outcome = await profile.SaveLogoAsync(CompanyId, UserId, Request.Body, Request.ContentLength, cancellationToken);
			return outcome switch
			{
				CompanyLogoOutcome.Done => Ok(await profile.LogoAsync(CompanyId, cancellationToken)),
				CompanyLogoOutcome.FileRejected => Fail(StatusCodes.Status400BadRequest, nameof(CompanyLogoOutcome.FileRejected), "Use a PNG, JPG or WebP picture that is not too large."),
				CompanyLogoOutcome.LogoChanged => Fail(StatusCodes.Status409Conflict, nameof(CompanyLogoOutcome.LogoChanged), "The logo was changed by someone else. Load it again."),
				_ => Fail(StatusCodes.Status503ServiceUnavailable, nameof(CompanyLogoOutcome.FileStorageUnavailable), "Files cannot be stored right now."),
			};
		}

		[HttpDelete(Logo)]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		public async Task<IActionResult> DeleteCompanyLogo(CancellationToken cancellationToken)
		{
			await profile.RemoveLogoAsync(CompanyId, cancellationToken);
			return NoContent();
		}

		[HttpGet("/api/billing/letterhead")]
		[ProducesResponseType(typeof(LetterheadDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetLetterhead([FromQuery] int? documentId, [FromQuery] int? sellerCompanyId, CancellationToken cancellationToken) =>
			await profile.LetterheadAsync(CompanyId, documentId, sellerCompanyId, cancellationToken) is { } head
				? Ok(head)
				: Fail(StatusCodes.Status404NotFound, "DocumentNotFound", "That document does not exist.");
	}
}
