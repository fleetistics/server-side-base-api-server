using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SalesManagement
{
	/// <summary>
	/// The reference lists of the Sales pages and the company picker. Any member of the company may read; the picker lists only the caller's visible Contacts companies (the public company gets an empty list).
	/// Errors: 400 <c>ValidationFailed</c> (a bad query).
	/// </summary>
	public class SalesLookupsController : AuthAPIController
	{
		public SalesLookupsController(ISalesLookupsService lookups)
		{
			mLookups = lookups;
		}

		/// <summary>Pipeline stages, temperatures and opportunity stages (with probability). Lead sources and owners come from <c>/api/contacts/lookups</c>.</summary>
		[HttpGet("/api/sales/lookups")]
		[ProducesResponseType(typeof(SalesLookupsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLookups(CancellationToken cancellationToken)
		{
			return Ok(await mLookups.GetLookupsAsync(cancellationToken));
		}

		/// <summary>The company picker: visible Contacts companies, in-pipeline first, then by name. <c>NotInPipeline</c> hides the ones that already have an entry.</summary>
		[HttpGet("/api/sales/companies")]
		[ProducesResponseType(typeof(SalesCompanyPickerDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> SearchCompanies([FromQuery] SalesCompanyQuery query, CancellationToken cancellationToken)
		{
			return Ok(await mLookups.SearchCompaniesAsync(CompanyId, UserId, query, cancellationToken));
		}

		private readonly ISalesLookupsService mLookups;
	}
}
