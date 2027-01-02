using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// Returns of delivered devices. The customer company asks, withdraws and adds tracking; the seller decides and settles. Every query is scoped to the CompanyId of the token.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>OrderNotFound</c>, <c>ReturnNotFound</c>; 409 <c>ReturnChanged</c>, <c>InvoiceNotIssued</c>, <c>StockRefused</c>.
	/// </summary>
	public class ReturnsController(IReturnService returns) : AuthAPIController
	{
		private const string Purchases = "/api/billing/purchases";
		private const string Sales = "/api/billing/sales";

		[HttpGet(Purchases + "/orders/{orderId:int}/returns")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetPurchaseReturns([FromRoute] int orderId, CancellationToken cancellationToken) => Answer(await returns.GetAsync(CompanyId, false, orderId, cancellationToken));

		[HttpPost(Purchases + "/orders/{orderId:int}/returns")]
		[Idempotent]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> CreatePurchaseReturn([FromRoute] int orderId, [FromBody] ReturnCreateDto body, CancellationToken cancellationToken) =>
			Answer(await returns.CreateAsync(CompanyId, UserId, false, orderId, body, cancellationToken));

		[HttpPost(Purchases + "/returns/{id:int}/withdraw")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> WithdrawPurchaseReturn([FromRoute] int id, [FromBody] ReturnStepDto body, CancellationToken cancellationToken) =>
			Answer(await returns.WithdrawAsync(CompanyId, UserId, false, id, body, cancellationToken));

		[HttpPut(Purchases + "/returns/{id:int}/tracking")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> TrackPurchaseReturn([FromRoute] int id, [FromBody] ReturnTrackingDto body, CancellationToken cancellationToken) =>
			Answer(await returns.TrackingAsync(CompanyId, UserId, false, id, body, cancellationToken));

		/// <summary>The returns the seller still has to handle.</summary>
		[HttpGet(Sales + "/returns")]
		[ProducesResponseType(typeof(ReturnListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOpenReturns(CancellationToken cancellationToken) => Ok(await returns.ListOpenAsync(CompanyId, cancellationToken));

		[HttpGet(Sales + "/orders/{orderId:int}/returns")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSalesReturns([FromRoute] int orderId, CancellationToken cancellationToken) => Answer(await returns.GetAsync(CompanyId, true, orderId, cancellationToken));

		[HttpPost(Sales + "/orders/{orderId:int}/returns")]
		[Idempotent]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> CreateSalesReturn([FromRoute] int orderId, [FromBody] ReturnCreateDto body, CancellationToken cancellationToken) =>
			Answer(await returns.CreateAsync(CompanyId, UserId, true, orderId, body, cancellationToken));

		[HttpPost(Sales + "/returns/{id:int}/withdraw")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> WithdrawSalesReturn([FromRoute] int id, [FromBody] ReturnStepDto body, CancellationToken cancellationToken) =>
			Answer(await returns.WithdrawAsync(CompanyId, UserId, true, id, body, cancellationToken));

		[HttpPut(Sales + "/returns/{id:int}/tracking")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> TrackSalesReturn([FromRoute] int id, [FromBody] ReturnTrackingDto body, CancellationToken cancellationToken) =>
			Answer(await returns.TrackingAsync(CompanyId, UserId, true, id, body, cancellationToken));

		[HttpPut(Sales + "/returns/{id:int}/approve")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ApproveReturn([FromRoute] int id, [FromBody] ReturnApproveDto body, CancellationToken cancellationToken) =>
			Answer(await returns.ApproveAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPut(Sales + "/returns/{id:int}/refuse")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RefuseReturn([FromRoute] int id, [FromBody] ReturnReasonDto body, CancellationToken cancellationToken) =>
			Answer(await returns.RefuseAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPut(Sales + "/returns/{id:int}/receive")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReceiveReturn([FromRoute] int id, [FromBody] ReturnReceiveDto body, CancellationToken cancellationToken) =>
			Answer(await returns.ReceiveAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPut(Sales + "/returns/{id:int}/replacement")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SendReplacement([FromRoute] int id, [FromBody] ReturnTrackingDto body, CancellationToken cancellationToken) =>
			Answer(await returns.ReplaceAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPut(Sales + "/returns/{id:int}/reject")]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RejectReturn([FromRoute] int id, [FromBody] ReturnReasonDto body, CancellationToken cancellationToken) =>
			Answer(await returns.RejectAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpGet(Sales + "/returns/{id:int}/settlement")]
		[ProducesResponseType(typeof(ReturnSettlementDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> GetSettlement([FromRoute] int id, [FromQuery] decimal? fee, CancellationToken cancellationToken) =>
			Answer(await returns.PreviewSettlementAsync(CompanyId, id, fee, cancellationToken));

		/// <summary>Closes a received return that ends in money. Records only: no money is sent.</summary>
		[HttpPost(Sales + "/returns/{id:int}/settle")]
		[Idempotent]
		[ProducesResponseType(typeof(OrderReturnsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SettleReturn([FromRoute] int id, [FromBody] ReturnSettleDto body, CancellationToken cancellationToken) =>
			Answer(await returns.SettleAsync(CompanyId, UserId, id, body, cancellationToken));

		private IActionResult Answer<T>(ReturnResult<T> result) => result.Outcome switch
		{
			ReturnOutcome.Done => Ok(result.Value),
			ReturnOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", result.Errors!.ToDictionary(e => e.Key, e => e.Value)),
			ReturnOutcome.OrderNotFound => Fail(StatusCodes.Status404NotFound, "OrderNotFound", "That order does not exist."),
			ReturnOutcome.ReturnNotFound => Fail(StatusCodes.Status404NotFound, "ReturnNotFound", "That return does not exist."),
			ReturnOutcome.Changed => Fail(StatusCodes.Status409Conflict, "ReturnChanged", "This return changed in the meantime. Read it again."),
			ReturnOutcome.InvoiceNotIssued => Fail(StatusCodes.Status409Conflict, "InvoiceNotIssued", result.Message ?? "Issue the invoice first."),
			ReturnOutcome.StockRefused => Fail(StatusCodes.Status409Conflict, "StockRefused", "That stock item can't take the units. Pick another one or don't change stock."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
