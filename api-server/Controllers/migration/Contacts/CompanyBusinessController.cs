using api_server.Controllers.Base;
using api_server.Controllers.Contacts.Services;
using api_server.Controllers.migration.Contacts.Dto;
using api_server.Controllers.migration.Contacts.Services;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Controllers.migration.Contacts
{
	/// <summary>The business side of one company contact (the customer), for the caller's company (the seller). Reads only; no new access rule.</summary>
	public class CompanyBusinessController : AuthAPIController
	{
		public CompanyBusinessController(ICompanyBusinessService business)
		{
			mBusiness = business;
		}

		[HttpGet("/api/contacts/companies/{companyId:int}/quotes")]
		[ProducesResponseType(typeof(CompanyQuotePageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetQuotes(int companyId, [FromQuery] CompanyListQuery query, CancellationToken cancellationToken)
		{
			var ownerId = CompanyId;
			return Answer(await mBusiness.QuotesAsync(ownerId, UserId, companyId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/companies/{companyId:int}/orders")]
		[ProducesResponseType(typeof(CompanyOrderPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetOrders(int companyId, [FromQuery] CompanyListQuery query, CancellationToken cancellationToken)
		{
			var ownerId = CompanyId;
			return Answer(await mBusiness.OrdersAsync(ownerId, UserId, companyId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/companies/{companyId:int}/work")]
		[ProducesResponseType(typeof(CompanyWorkPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetWork(int companyId, [FromQuery] CompanyWorkQuery query, CancellationToken cancellationToken)
		{
			var ownerId = CompanyId;
			return Answer(await mBusiness.WorkAsync(ownerId, UserId, companyId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/companies/{companyId:int}/ledger")]
		[ProducesResponseType(typeof(CompanyLedgerDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetLedger(int companyId, [FromQuery] CompanyPagingQuery query, CancellationToken cancellationToken)
		{
			var ownerId = CompanyId;
			return Answer(await mBusiness.LedgerAsync(ownerId, UserId, companyId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/companies/{companyId:int}/jobs")]
		[ProducesResponseType(typeof(CompanyScheduleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSchedule(int companyId, [FromQuery] CompanyScheduleQuery query, CancellationToken cancellationToken)
		{
			var ownerId = CompanyId;
			return Answer(await mBusiness.ScheduleAsync(ownerId, UserId, companyId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/companies/{companyId:int}/pricing")]
		[ProducesResponseType(typeof(CompanyPricingDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetPricing(int companyId, [FromQuery] CompanyPagingQuery query, CancellationToken cancellationToken)
		{
			var ownerId = CompanyId;
			return Answer(await mBusiness.PricingAsync(ownerId, UserId, companyId, query, cancellationToken));
		}

		private IActionResult Answer<T>(ContactResult<T> result) => result.Outcome switch
		{
			ContactOutcome.Done => Ok(result.Value),
			ContactOutcome.NotFound => Problem(title: "Not found", statusCode: StatusCodes.Status404NotFound),
			_ => Problem(title: "Invalid input", detail: result.Message, statusCode: StatusCodes.Status400BadRequest),
		};

		private readonly ICompanyBusinessService mBusiness;
	}
}
