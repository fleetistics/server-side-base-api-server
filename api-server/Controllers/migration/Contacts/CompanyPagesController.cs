using api_server.Controllers.Base;
using api_server.Controllers.Contacts.Services;
using api_server.Controllers.migration.Contacts.Dto;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Controllers.migration.Contacts
{
	/// <summary>The reads of the Companies page, beside <c>GET /api/contacts/companies</c>, with the same visibility and no new access rule.</summary>
	public class CompanyPagesController : AuthAPIController
	{
		public CompanyPagesController(ICompanyPagesService companies)
		{
			mCompanies = companies;
		}

		[HttpGet("/api/contacts/companies/page")]
		[ProducesResponseType(typeof(CompanyPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetPage([FromQuery] CompanyPageQuery query, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Answer(await mCompanies.CompanyPageAsync(companyId, UserId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/companies/summary")]
		[ProducesResponseType(typeof(CompanySummaryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetSummary([FromQuery] CompanyFilterQuery query, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Ok(await mCompanies.CompanySummaryAsync(companyId, UserId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/companies/filter-options")]
		[ProducesResponseType(typeof(CompanyFilterOptionsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetFilterOptions(CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Ok(await mCompanies.CompanyFilterOptionsAsync(companyId, UserId, cancellationToken));
		}

		[HttpGet("/api/contacts/companies/export")]
		[ProducesResponseType(typeof(CompanyExportDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetExport([FromQuery] CompanySortQuery query, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Answer(await mCompanies.CompanyExportAsync(companyId, UserId, query, cancellationToken));
		}

		private IActionResult Answer<T>(ContactResult<T> result) =>
			result.Outcome == ContactOutcome.Done ? Ok(result.Value) : Problem(title: "Invalid input", detail: result.Message, statusCode: StatusCodes.Status400BadRequest);

		private readonly ICompanyPagesService mCompanies;
	}
}
