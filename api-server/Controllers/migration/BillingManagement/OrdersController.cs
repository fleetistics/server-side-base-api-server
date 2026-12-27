using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The orders of the caller's company (the seller). Any member may read and write; every query is scoped to the CompanyId of the token. A caller in the public company reads empty lists, gets 404 for any order,
	/// and every write answers 400 <c>NoCompany</c>. There is no delete. Convert (quote to order) is on the quotes route.
	/// Errors: 400 <c>ValidationFailed</c>, 400 <c>NoCompany</c>, 400 <c>InvalidBuyer</c> (BuyerCompanyId), 400 <c>InvalidContact</c> (BuyerContactUserId), 400 <c>InvalidProduct</c> (Lines[i].ProductId),
	/// 404 <c>OrderNotFound</c>, 409 <c>OrderStatusChanged</c>, 409 <c>OrderInvoiced</c> (cancel of an order with a non-void invoice).
	/// </summary>
	public class OrdersController : AuthAPIController
	{
		public OrdersController(IOrdersService orders)
		{
			mOrders = orders;
		}

		/// <summary>The tax rate about to be copied, today in the seller's zone, the shipping methods and the payment terms.</summary>
		[HttpGet("/api/billing/orders/settings")]
		[ProducesResponseType(typeof(OrderSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSettings(CancellationToken cancellationToken)
		{
			return Ok(await mOrders.GetSettingsAsync(CompanyId, cancellationToken));
		}

		/// <summary>The caller's own book for the wizard's customer search, with each account's billing settings and people. <c>search</c> is a case-insensitive contains on name, account number or a location city; <c>limit</c> 1..50 (default 20).</summary>
		[HttpGet("/api/billing/orders/accounts")]
		[ProducesResponseType(typeof(OrderAccountListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetAccounts([FromQuery] OrderAccountQuery query, CancellationToken cancellationToken)
		{
			return Ok(await mOrders.FindAccountsAsync(CompanyId, UserId, query, cancellationToken));
		}

		/// <summary>The company's orders without lines, newest first (issue date, then id), with the summary numbers. Search and filters are done in the page.</summary>
		[HttpGet("/api/billing/orders")]
		[ProducesResponseType(typeof(OrderListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOrders(CancellationToken cancellationToken)
		{
			return Ok(await mOrders.ListAsync(CompanyId, cancellationToken));
		}

		/// <summary>One order with its lines.</summary>
		[HttpGet("/api/billing/orders/{id:int}")]
		[ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetOrder([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mOrders.GetAsync(CompanyId, id, cancellationToken);
			return result.Outcome == OrderOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>
		/// The New Order wizard: creates the accepted quote and its order in one transaction, or only a draft quote (<c>AsDraft</c>). Needs an <c>Idempotency-Key</c> header (a GUID): the same key answers the first result again.
		/// 201 with the quote's id and number and the order (null for a draft), no Location.
		/// </summary>
		[Idempotent]
		[HttpPost("/api/billing/orders/wizard")]
		[ProducesResponseType(typeof(OrderWizardResultDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateWizardOrder([FromBody] OrderCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mOrders.CreateWizardAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == OrderOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>Open to Completed (no body). A second call answers 409 <c>OrderStatusChanged</c>.</summary>
		[HttpPost("/api/billing/orders/{id:int}/complete")]
		[ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CompleteOrder([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mOrders.CompleteAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == OrderOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Open to Cancelled; the reason is required (1..500).</summary>
		[HttpPost("/api/billing/orders/{id:int}/cancel")]
		[ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CancelOrder([FromRoute] int id, [FromBody] OrderCancelDto body, CancellationToken cancellationToken)
		{
			var result = await mOrders.CancelAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == OrderOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(OrderResult<T> result) => result.Outcome switch
		{
			OrderOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(OrderOutcome.NoCompany), "You are not in a company."),
			OrderOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", Fields(result)),
			OrderOutcome.OrderNotFound => Fail(StatusCodes.Status404NotFound, nameof(OrderOutcome.OrderNotFound), "There is no such order."),
			OrderOutcome.OrderStatusChanged => Fail(StatusCodes.Status409Conflict, nameof(OrderOutcome.OrderStatusChanged), "The status of this order has changed. Reload it and try again."),
			OrderOutcome.ManagedInQuotesOrders => Fail(StatusCodes.Status409Conflict, nameof(OrderOutcome.ManagedInQuotesOrders), "This order is managed on Quotes & Orders."),
			OrderOutcome.OrderInvoiced => Fail(StatusCodes.Status409Conflict, nameof(OrderOutcome.OrderInvoiced), "This order has an invoice and cannot be cancelled. Void the invoice first."),
			OrderOutcome.InvalidBuyer => FailFields(StatusCodes.Status400BadRequest, nameof(OrderOutcome.InvalidBuyer), "That customer is not available.",
				new Dictionary<string, string[]> { ["BuyerCompanyId"] = ["Choose one of your active accounts."] }),
			OrderOutcome.InvalidContact => FailFields(StatusCodes.Status400BadRequest, nameof(OrderOutcome.InvalidContact), "That contact is not available.",
				new Dictionary<string, string[]> { ["BuyerContactUserId"] = ["Choose a person of that account from your contacts."] }),
			OrderOutcome.InvalidProduct => FailFields(StatusCodes.Status400BadRequest, nameof(OrderOutcome.InvalidProduct), "A product is not available.", Fields(result)),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private static Dictionary<string, string[]> Fields<T>(OrderResult<T> result) => result.Errors?.ToDictionary(e => e.Key, e => e.Value) ?? [];

		private readonly IOrdersService mOrders;
	}
}
