using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The buyer's view of the billing documents: the quotes, orders and invoices where the caller's company is the buyer, its statement and its subscription (recurring charges). Read only. Any member may read; every query
	/// is scoped to the CompanyId of the token as the buyer, and the DTOs hold what the print view shows, nothing internal. A document of another buyer, a draft quote that is not the buyer's own request and any invoice
	/// that was never issued answer 404 like a missing one.
	/// Errors: 400 <c>ValidationFailed</c> (Status, Source, Sort, Page, PageSize, Month), <c>NoCompany</c> (statement); 404 <c>QuoteNotFound</c>, <c>OrderNotFound</c>, <c>InvoiceNotFound</c>, <c>SellerNotFound</c>.
	/// </summary>
	public class PurchasesController : AuthAPIController
	{
		public PurchasesController(IPurchasesService purchases, IPurchaseInvoicesService invoices, IPurchaseAccountService account)
		{
			mPurchases = purchases;
			mInvoices = invoices;
			mAccount = account;
		}

		/// <summary>Whether the caller's company is a seller (owns a book row), and the sellers it buys from, oldest book row first (also for a suspended or archived buyer).</summary>
		[HttpGet("/api/billing/purchases/context")]
		[ProducesResponseType(typeof(PurchaseContextDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetContext(CancellationToken cancellationToken) => Ok(await mPurchases.GetContextAsync(CompanyId, cancellationToken));

		/// <summary>The caller's quotes: Sent, Accepted, Declined (shown expired when past the expiry date) and its own Quick Order requests (shown requested), newest first, with the KPI counts. <c>sellerCompanyId</c> narrows to one seller.</summary>
		[HttpGet("/api/billing/purchases/quotes")]
		[ProducesResponseType(typeof(PurchaseQuoteListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetQuotes([FromQuery] PurchaseSellerQuery query, CancellationToken cancellationToken) =>
			Ok(await mPurchases.ListQuotesAsync(CompanyId, query.SellerCompanyId, cancellationToken));

		/// <summary>One quote with its lines; also the print data.</summary>
		[HttpGet("/api/billing/purchases/quotes/{id:int}")]
		[ProducesResponseType(typeof(PurchaseQuoteDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetQuote([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mPurchases.GetQuoteAsync(CompanyId, id, cancellationToken);
			return result.Outcome == PurchaseOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>The caller's orders, newest first, with Open, Completed and Spend YTD (completed orders' totals this year). <c>sellerCompanyId</c> narrows to one seller.</summary>
		[HttpGet("/api/billing/purchases/orders")]
		[ProducesResponseType(typeof(PurchaseOrderListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOrders([FromQuery] PurchaseSellerQuery query, CancellationToken cancellationToken) =>
			Ok(await mPurchases.ListOrdersAsync(CompanyId, query.SellerCompanyId, cancellationToken));

		/// <summary>One order with its lines; also the print data.</summary>
		[HttpGet("/api/billing/purchases/orders/{id:int}")]
		[ProducesResponseType(typeof(PurchaseOrderDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetOrder([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mPurchases.GetOrderAsync(CompanyId, id, cancellationToken);
			return result.Outcome == PurchaseOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>
		/// One page of the caller's issued, void and closed invoices (drafts are never shown). <c>search</c>: case-insensitive contains on number, seller and order number; <c>status</c>: all (default), open, partial, past-due,
		/// paid, void, closed; <c>source</c>: order, recurring, manual; <c>sort</c>: date (default), due, amount, seller; <c>descending</c> default true; <c>page</c> from 1; <c>pageSize</c> 1..100 (default 25).
		/// The summary covers all the visible invoices after the seller filter, not the other filters.
		/// </summary>
		[HttpGet("/api/billing/purchases/invoices")]
		[ProducesResponseType(typeof(PurchaseInvoiceListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetInvoices([FromQuery] PurchaseInvoiceListQuery query, CancellationToken cancellationToken) =>
			Ok(await mInvoices.ListAsync(CompanyId, query, cancellationToken));

		/// <summary>One invoice with its lines and valid payments; also the print data.</summary>
		[HttpGet("/api/billing/purchases/invoices/{id:int}")]
		[ProducesResponseType(typeof(PurchaseInvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetInvoice([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mInvoices.GetAsync(CompanyId, id, cancellationToken);
			return result.Outcome == PurchaseOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>The seller's statement of the caller's account for a month (default the seller's current month): the item 15 statement, unchanged. <c>sellerCompanyId</c> omitted means the oldest book row.</summary>
		[HttpGet("/api/billing/purchases/statement")]
		[ProducesResponseType(typeof(StatementDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetStatement([FromQuery] PurchaseSellerQuery query, [FromQuery] DateOnly? month, CancellationToken cancellationToken)
		{
			var result = await mAccount.GetStatementAsync(CompanyId, query.SellerCompanyId, month, cancellationToken);
			return result.Outcome == PurchaseOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>The caller's account with one seller: customer since, status, active plans, the next invoice before tax, billing details, open invoices and the quotes to sign. <c>sellerCompanyId</c> omitted means the oldest book row.</summary>
		[HttpGet("/api/billing/purchases/account")]
		[ProducesResponseType(typeof(PurchaseAccountDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetAccount([FromQuery] PurchaseSellerQuery query, CancellationToken cancellationToken)
		{
			var result = await mAccount.GetAccountAsync(CompanyId, query.SellerCompanyId, cancellationToken);
			return result.Outcome == PurchaseOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>One page of the caller's payments to one seller on issued, void or closed invoices, newest first, with the money received over all pages.</summary>
		[HttpGet("/api/billing/purchases/payments")]
		[ProducesResponseType(typeof(PurchasePaymentListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetPayments([FromQuery] PurchasePaymentsQuery query, CancellationToken cancellationToken)
		{
			var result = await mAccount.GetPaymentsAsync(CompanyId, query, cancellationToken);
			return result.Outcome == PurchaseOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>All the payments of a year (or of all years) as CSV, newest first: Payment, Date, Method, Invoice, Amount, Status.</summary>
		[HttpGet("/api/billing/purchases/payments/export")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "text/csv")]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> ExportPayments([FromQuery] PurchasePaymentExportQuery query, CancellationToken cancellationToken)
		{
			var result = await mAccount.ExportPaymentsAsync(CompanyId, query, cancellationToken);
			if (result.Outcome != PurchaseOutcome.Done) return Failure(result);
			return File(result.Value!, "text/csv; charset=utf-8", query.Year is { } year ? $"payments-{year}.csv" : "payments.csv");
		}

		/// <summary>The caller's recurring charges from one seller, with the monthly total and the licence count. <c>sellerCompanyId</c> omitted means the oldest book row.</summary>
		[HttpGet("/api/billing/purchases/subscription")]
		[ProducesResponseType(typeof(PurchaseSubscriptionDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetSubscription([FromQuery] PurchaseSellerQuery query, CancellationToken cancellationToken)
		{
			var result = await mAccount.GetSubscriptionAsync(CompanyId, query.SellerCompanyId, cancellationToken);
			return result.Outcome == PurchaseOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(PurchaseResult<T> result) => result.Outcome switch
		{
			PurchaseOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(PurchaseOutcome.NoCompany), "You are not in a company."),
			PurchaseOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", result.Errors?.ToDictionary(e => e.Key, e => e.Value) ?? []),
			PurchaseOutcome.QuoteNotFound => Fail(StatusCodes.Status404NotFound, nameof(PurchaseOutcome.QuoteNotFound), "That quote was not found."),
			PurchaseOutcome.OrderNotFound => Fail(StatusCodes.Status404NotFound, nameof(PurchaseOutcome.OrderNotFound), "That order was not found."),
			PurchaseOutcome.InvoiceNotFound => Fail(StatusCodes.Status404NotFound, nameof(PurchaseOutcome.InvoiceNotFound), "That invoice was not found."),
			PurchaseOutcome.SellerNotFound => Fail(StatusCodes.Status404NotFound, nameof(PurchaseOutcome.SellerNotFound), "That supplier was not found."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private readonly IPurchasesService mPurchases;
		private readonly IPurchaseInvoicesService mInvoices;
		private readonly IPurchaseAccountService mAccount;
	}
}
