using api_server.Controllers.Base;
using api_server.Idempotency;
using api_server.Jobs;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SalesManagement
{
	/// <summary>
	/// The Sales quotes of the company of the session. A quote whose customer the caller does not see in Contacts does not exist here.
	/// Errors: 400 <c>ValidationFailed</c>, <c>NoCompany</c>; 404 <c>QuoteNotFound</c>; 409 <c>QuoteStatus</c>, <c>QuoteChanged</c>, <c>QuoteExpired</c>, <c>QuoteTotalZero</c>.
	/// </summary>
	public class SalesQuotesController(ISalesQuoteService quotes) : AuthAPIController
	{
		private const string Route = "/api/sales/quotes";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(SalesQuotePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesQuotes([FromQuery] SalesQuoteListQuery query, CancellationToken cancellationToken) =>
			Ok(await quotes.ListAsync(CompanyId, UserId, query, cancellationToken));

		[HttpGet(Route + "/summary")]
		[ProducesResponseType(typeof(SalesQuoteSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesQuoteSummary(CancellationToken cancellationToken) => Ok(await quotes.SummaryAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Route + "/settings")]
		[ProducesResponseType(typeof(SalesQuoteSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesQuoteSettings([FromQuery] int? companyId, CancellationToken cancellationToken) =>
			Ok(await quotes.SettingsAsync(CompanyId, UserId, companyId, cancellationToken));

		[HttpGet(Route + "/{id:int}")]
		[ProducesResponseType(typeof(SalesQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSalesQuote([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await quotes.GetAsync(CompanyId, UserId, id, cancellationToken));

		/// <summary>A draft. Needs an <c>Idempotency-Key</c> header (a GUID). 201.</summary>
		[Idempotent]
		[HttpPost(Route)]
		[ProducesResponseType(typeof(CreatedJobQuoteDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateSalesQuote([FromBody] SaveSalesQuoteDto body, CancellationToken cancellationToken)
		{
			var result = await quotes.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == SalesQuoteOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		[HttpPut(Route + "/{id:int}")]
		[ProducesResponseType(typeof(SalesQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateSalesQuote([FromRoute] int id, [FromBody] UpdateSalesQuoteDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/send")]
		[ProducesResponseType(typeof(SalesQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> SendSalesQuote([FromRoute] int id, [FromBody] SalesQuoteStepDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.SendAsync(CompanyId, UserId, id, body.Version, cancellationToken));

		[HttpPost(Route + "/{id:int}/expiry")]
		[ProducesResponseType(typeof(SalesQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetSalesQuoteExpiry([FromRoute] int id, [FromBody] SalesQuoteExpiryDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.ExpiryAsync(CompanyId, UserId, id, body, cancellationToken));

		/// <summary>Accepts a sent quote and creates and issues its invoice.</summary>
		[HttpPost(Route + "/{id:int}/accept")]
		[ProducesResponseType(typeof(SalesQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> AcceptSalesQuote([FromRoute] int id, [FromBody] SalesQuoteStepDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.AcceptAsync(CompanyId, UserId, id, body.Version, cancellationToken));

		[HttpPost(Route + "/{id:int}/decline")]
		[ProducesResponseType(typeof(SalesQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> DeclineSalesQuote([FromRoute] int id, [FromBody] SalesQuoteStepDto body, CancellationToken cancellationToken) =>
			Answer(await quotes.DeclineAsync(CompanyId, UserId, id, body.Version, cancellationToken));

		private IActionResult Answer<T>(SalesQuoteResult<T> result) => result.Outcome == SalesQuoteOutcome.Done ? Ok(result.Value) : Failure(result);

		private ObjectResult Failure<T>(SalesQuoteResult<T> result) => result.Outcome switch
		{
			SalesQuoteOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", result.Errors!.ToDictionary(e => e.Key, e => e.Value)),
			SalesQuoteOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(SalesQuoteOutcome.NoCompany), "You are not in a company."),
			SalesQuoteOutcome.QuoteNotFound => Fail(StatusCodes.Status404NotFound, nameof(SalesQuoteOutcome.QuoteNotFound), "There is no such quote."),
			SalesQuoteOutcome.QuoteStatus => Fail(StatusCodes.Status409Conflict, nameof(SalesQuoteOutcome.QuoteStatus), "The status of this quote does not allow this."),
			SalesQuoteOutcome.QuoteChanged => Fail(StatusCodes.Status409Conflict, nameof(SalesQuoteOutcome.QuoteChanged), "This quote was changed by someone else. Reload it and try again."),
			SalesQuoteOutcome.QuoteExpired => Fail(StatusCodes.Status409Conflict, nameof(SalesQuoteOutcome.QuoteExpired), "This quote has expired. Set a new expiry date first."),
			SalesQuoteOutcome.QuoteTotalZero => Fail(StatusCodes.Status409Conflict, nameof(SalesQuoteOutcome.QuoteTotalZero), "This quote has a total of 0, so there is nothing to invoice."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
