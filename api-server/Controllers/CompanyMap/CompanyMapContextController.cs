using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyMap
{
	/// <summary>Live map data of the caller's company (see companyMapContext_spec.md).</summary>
	public class CompanyMapContextController : AuthAPIController
	{
		public CompanyMapContextController(ICompanyMapContextService service)
		{
			mService = service;
		}

		/// <summary>
		/// Changes to the company map since <c>DbLastUpdate</c> in the body (unix ms, the DbLastUpdate of the previous response),
		/// or a full snapshot (DoReloadAll) when it is missing. <c>MemberSetHash</c> is the hash of the last member list received:
		/// when it differs, the answer carries the current member ids so the client can drop users who left.
		/// 204 when nothing changed; 403 when the caller is not an active user of the company; 410 when the company is not an
		/// active Account company. POST only because the request is a body; the call changes nothing.
		/// </summary>
		[HttpPost("/api/company/map-context")]
		[ProducesResponseType(typeof(CompanyMapContextDelta), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetContextDelta([FromBody] CompanyMapContextRequest request, CancellationToken cancellationToken)
		{
			CompanyMapContextResult result;
			try
			{
				result = await mService.GetContextDeltaAsync(UserId, CompanyId, request ?? new CompanyMapContextRequest(), cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The client went away (timeout, tab closed, a newer poll); nobody reads this response.
				return StatusCode(StatusCodes.Status499ClientClosedRequest);
			}
			return result.Outcome switch
			{
				CompanyMapContextOutcome.CompanyUnavailable => Fail(StatusCodes.Status410Gone, "CompanyMapGone", "The company map is not available for this company."),
				CompanyMapContextOutcome.Forbidden => Fail(StatusCodes.Status403Forbidden, "CompanyMapForbidden", "You may not see this company's map."),
				CompanyMapContextOutcome.NoChanges => NoContent(),
				_ => Ok(result.Delta)
			};
		}

		private readonly ICompanyMapContextService mService;
	}
}
