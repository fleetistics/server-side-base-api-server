using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The buyer reads, signs and declines a quote made on Quotes &amp; Orders. Any member of the company; every query is scoped to the CompanyId of the token as the buyer.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>QuoteNotFound</c>; 409 <c>QuoteRevised</c>, <c>QuoteExpired</c>, <c>QuoteWithdrawn</c>, <c>QuoteAlreadyAnswered</c>, <c>CreditUnavailable</c>, <c>ContentChanged</c>.
	/// </summary>
	public class PurchaseSigningController(IPurchaseSigningService signing) : AuthAPIController
	{
		private const string Route = "/api/billing/purchases/quotes/{id:int}";

		[HttpGet(Route + "/signing")]
		[ProducesResponseType(typeof(SalesSigningDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> GetQuoteSigning([FromRoute] int id, CancellationToken cancellationToken) => Answer(await signing.GetAsync(CompanyId, id, cancellationToken, UserId));

		[HttpPost(Route + "/sign")]
		[Idempotent]
		[ProducesResponseType(typeof(SalesSigningDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SignQuote([FromRoute] int id, [FromBody] SalesSignDto body, CancellationToken cancellationToken) =>
			Answer(await signing.SignAsync(CompanyId, UserId, id, body, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken, Request.Headers.UserAgent.ToString()));

		[HttpPost(Route + "/decline")]
		[Idempotent]
		[ProducesResponseType(typeof(SalesSigningDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeclineSalesQuote([FromRoute] int id, [FromBody] SalesDeclineDto body, CancellationToken cancellationToken) =>
			Answer(await signing.DeclineAsync(CompanyId, UserId, id, body, cancellationToken));

		private IActionResult Answer(SalesResult<SalesSigningDto> result) => result.Outcome switch
		{
			SalesOutcome.Done => Ok(result.Value),
			SalesOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", result.Errors!.ToDictionary(e => e.Key, e => e.Value)),
			SalesOutcome.QuoteNotFound => Fail(StatusCodes.Status404NotFound, "QuoteNotFound", "There is no such quote."),
			SalesOutcome.Revised => Fail(StatusCodes.Status409Conflict, "QuoteRevised", "This quote was revised. Read the new version before you answer."),
			SalesOutcome.Expired => Fail(StatusCodes.Status409Conflict, "QuoteExpired", "This quote expired and can't be signed."),
			SalesOutcome.Withdrawn => Fail(StatusCodes.Status409Conflict, "QuoteWithdrawn", "The seller withdrew this quote."),
			SalesOutcome.AlreadyAnswered => Fail(StatusCodes.Status409Conflict, "QuoteAlreadyAnswered", "This quote is already answered."),
			SalesOutcome.CreditUnavailable => Fail(StatusCodes.Status409Conflict, "CreditUnavailable", "The account credit on this quote is no longer available. Ask for a new revision."),
			SalesOutcome.ContentChanged => Fail(StatusCodes.Status409Conflict, "ContentChanged", "The stored copy no longer matches its record."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
