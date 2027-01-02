using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// Requests for a quote. The customer's routes are scoped to the CompanyId of the token as the buyer, the seller's to it as the seller.
	/// Errors: 400 <c>ValidationFailed</c>; 403 <c>NotAnAccount</c>; 404 <c>RequestNotFound</c>, <c>OrderNotFound</c>; 409 <c>RequestChanged</c>, <c>QuickOrderLimit</c>.
	/// </summary>
	public class QuoteRequestsController(IQuoteRequestService requests) : AuthAPIController
	{
		private const string Buyer = "/api/billing/purchases";
		private const string Seller = "/api/billing/sales/quote-requests";

		[HttpGet(Buyer + "/quote-requests")]
		[ProducesResponseType(typeof(QuoteRequestPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetMyQuoteRequests([FromQuery] int? sellerCompanyId, CancellationToken cancellationToken) =>
			Answer(await requests.MineAsync(CompanyId, sellerCompanyId, cancellationToken), "OrderNotFound");

		[HttpPost(Buyer + "/quote-requests")]
		[Idempotent]
		[ProducesResponseType(typeof(QuoteRequestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateQuoteRequest([FromBody] QuoteRequestWriteDto body, CancellationToken cancellationToken) =>
			Answer(await requests.CreateAsync(CompanyId, UserId, body, cancellationToken), "OrderNotFound");

		[HttpPost(Buyer + "/orders/{id:int}/reorder")]
		[Idempotent]
		[ProducesResponseType(typeof(QuoteRequestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReorderPurchase([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await requests.ReorderAsync(CompanyId, UserId, id, cancellationToken), "OrderNotFound");

		[HttpGet(Seller)]
		[ProducesResponseType(typeof(List<QuoteRequestDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOpenQuoteRequests(CancellationToken cancellationToken) => Ok(await requests.OpenAsync(CompanyId, cancellationToken));

		[HttpGet(Seller + "/{id:int}/start")]
		[ProducesResponseType(typeof(QuoteRequestStartDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> StartQuoteRequest([FromRoute] int id, CancellationToken cancellationToken) =>
			Answer(await requests.StartAsync(CompanyId, id, cancellationToken), "RequestNotFound");

		[HttpPut(Seller + "/{id:int}/close")]
		[ProducesResponseType(typeof(List<QuoteRequestDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CloseQuoteRequest([FromRoute] int id, [FromBody] QuoteRequestCloseDto body, CancellationToken cancellationToken) =>
			Answer(await requests.CloseAsync(CompanyId, UserId, id, body, cancellationToken), "RequestNotFound");

		/// <summary><paramref name="notFound"/>: what a missing row is on this route.</summary>
		private IActionResult Answer<T>(OrderResult<T> result, string notFound) => result.Outcome switch
		{
			OrderOutcome.Done => Ok(result.Value),
			OrderOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", result.Errors!.ToDictionary(e => e.Key, e => e.Value)),
			OrderOutcome.NotAnAccount => Fail(StatusCodes.Status403Forbidden, "NotAnAccount", "Your company is not a customer account of this seller."),
			OrderOutcome.OrderNotFound => Fail(StatusCodes.Status404NotFound, notFound, notFound == "OrderNotFound" ? "There is no such order." : "There is no such request."),
			OrderOutcome.OrderStatusChanged => Fail(StatusCodes.Status409Conflict, "RequestChanged", "This request changed. Read it again."),
			OrderOutcome.QuickOrderLimit => Fail(StatusCodes.Status409Conflict, "QuickOrderLimit", "You already have the most open requests this seller accepts. Wait for them to be handled."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
