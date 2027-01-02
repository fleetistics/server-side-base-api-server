using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The invoices of the caller's company (the seller), their payments, and the invoice of an order. Any member may read and write; every query is scoped to the CompanyId of the token. A caller in the public company
	/// sees the invoices of its jobs; only the create of an invoice without a job answers it 400 <c>NoCompany</c>. There is no delete: a wrong invoice is voided, a wrong payment is voided.
	/// Errors: 400 <c>ValidationFailed</c>, <c>NoCompany</c>, <c>InvalidBuyer</c> (BuyerCompanyId), <c>InvalidContact</c> (BuyerContactUserId), <c>InvalidProduct</c> (Lines[i].ProductId);
	/// 404 <c>InvoiceNotFound</c>, <c>PaymentNotFound</c>, <c>OrderNotFound</c>; 409 <c>InvoiceStatusChanged</c>, <c>InvoiceChanged</c>, <c>InvoiceHasPayments</c>, <c>AmountExceedsBalance</c>,
	/// <c>PaymentStatusChanged</c>, <c>OrderAlreadyInvoiced</c>, <c>OrderStatusChanged</c>, <c>OrderNothingToInvoice</c>,
	/// <c>JobStep</c>, <c>JobHasInvoice</c>; 404 <c>JobNotFound</c>.
	/// </summary>
	public class InvoicesController : AuthAPIController
	{
		public InvoicesController(IInvoicesService invoices, IInvoicePaymentsService payments)
		{
			mInvoices = invoices;
			mPayments = payments;
		}

		/// <summary>Today in the seller's zone, the tax rate about to be copied, the payment methods and the payment terms.</summary>
		[HttpGet("/api/billing/invoices/settings")]
		[ProducesResponseType(typeof(InvoiceSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSettings(CancellationToken cancellationToken)
		{
			return Ok(await mInvoices.GetSettingsAsync(CompanyId, cancellationToken));
		}

		/// <summary>
		/// One page of the company's invoices, without lines, with the KPI summary of the whole book (<c>Summary</c>) and the figures of the matching rows (<c>Filtered</c>). <c>search</c>: case-insensitive contains on number, customer and order number;
		/// <c>status</c>: all (default), draft, open, partial, past-due, paid, void, closed, unpaid (issued with a balance above 0), paid-month (with a payment counted in PaidThisMonth); <c>buyerCompanyId</c>: only that buyer account; <c>archived</c> true = archived and not archived together; <c>sort</c>: date (default), due, amount, customer;
		/// <c>descending</c> default true; <c>jobsOnly</c>: only invoices of jobs, summary included; <c>kind</c>: one-time or monthly; <c>page</c> from 1; <c>pageSize</c> 1..100 (default 25).
		/// </summary>
		[HttpGet("/api/billing/invoices")]
		[ProducesResponseType(typeof(InvoiceListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetInvoices([FromQuery] InvoiceListQuery query, CancellationToken cancellationToken)
		{
			return Ok(await mInvoices.ListAsync(CompanyId, query, cancellationToken));
		}

		/// <summary>All the invoices the list's query matches, as a CSV file (UTF-8 with a byte-order mark). Same query and the same 400 errors; paging is ignored.</summary>
		[HttpGet("/api/billing/invoices/export")]
		[Produces("text/csv")]
		[ProducesResponseType(StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> ExportInvoices([FromQuery] InvoiceListQuery query, CancellationToken cancellationToken)
		{
			var (content, fileName) = await mInvoices.ExportAsync(CompanyId, query, cancellationToken);
			return File(content, "text/csv; charset=utf-8", fileName);
		}

		/// <summary>One invoice with its lines, payments and activity.</summary>
		[HttpGet("/api/billing/invoices/{id:int}")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetInvoice([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mInvoices.GetAsync(CompanyId, id, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>A draft with one blank line for a buyer account and one of its people. Needs an <c>Idempotency-Key</c> header (a GUID): the same key answers the first result again. 201, no Location.</summary>
		[Idempotent]
		[HttpPost("/api/billing/invoices")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateInvoice([FromBody] InvoiceCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mInvoices.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>Replaces a draft (the whole form and the <c>Version</c> as loaded). Any other status answers 409 <c>InvoiceStatusChanged</c>; a stale Version 409 <c>InvoiceChanged</c>.</summary>
		[HttpPut("/api/billing/invoices/{id:int}")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutInvoice([FromRoute] int id, [FromBody] InvoicePutDto body, CancellationToken cancellationToken)
		{
			var result = await mInvoices.UpdateAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Draft to Issued: copies the buyer, sets the issue and due dates. <c>IssueDate</c> defaults to today and may be earlier. A second call answers 409 <c>InvoiceStatusChanged</c>.</summary>
		[HttpPost("/api/billing/invoices/{id:int}/issue")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> IssueInvoice([FromRoute] int id, [FromBody] InvoiceIssueDto body, CancellationToken cancellationToken)
		{
			var result = await mInvoices.IssueAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>A draft, or an issued invoice with no valid payment, to Void. The reason is required (1..500). A recurring invoice frees its month.</summary>
		[HttpPost("/api/billing/invoices/{id:int}/void")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> VoidInvoice([FromRoute] int id, [FromBody] InvoiceReasonDto body, CancellationToken cancellationToken)
		{
			var result = await mInvoices.VoidAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>An issued invoice with a balance to Closed: the balance is written off. The reason is required (1..500). A paid invoice answers 409 <c>InvoiceStatusChanged</c>.</summary>
		[HttpPost("/api/billing/invoices/{id:int}/close")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CloseInvoice([FromRoute] int id, [FromBody] InvoiceReasonDto body, CancellationToken cancellationToken)
		{
			var result = await mInvoices.CloseAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Hides an invoice from the default list. Already archived answers 409 <c>InvoiceStatusChanged</c>.</summary>
		[HttpPost("/api/billing/invoices/{id:int}/archive")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ArchiveInvoice([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mInvoices.SetArchivedAsync(CompanyId, UserId, id, true, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Shows an archived invoice again. Not archived answers 409 <c>InvoiceStatusChanged</c>.</summary>
		[HttpPost("/api/billing/invoices/{id:int}/unarchive")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UnarchiveInvoice([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mInvoices.SetArchivedAsync(CompanyId, UserId, id, false, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>A new draft with the lines and settings of this invoice, whatever its status. Needs an <c>Idempotency-Key</c> header (a GUID). 201.</summary>
		[Idempotent]
		[HttpPost("/api/billing/invoices/{id:int}/duplicate")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DuplicateInvoice([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mInvoices.DuplicateAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>
		/// A draft invoice from an Open or Completed order: the one-time lines, the order's discount, shipping, terms and rate. Needs an <c>Idempotency-Key</c> header (a GUID). 201. The thing created is the invoice, so the errors are
		/// invoice codes: a cancelled order 409 <c>OrderStatusChanged</c>, an order that already has an invoice 409 <c>OrderAlreadyInvoiced</c>, an order with no one-time line 409 <c>OrderNothingToInvoice</c>.
		/// </summary>
		[Idempotent]
		[HttpPost("/api/billing/orders/{id:int}/invoice")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateInvoiceFromOrder([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mInvoices.CreateFromOrderAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>
		/// A draft invoice from a completed, invoiced or paid customer job. Needs an <c>Idempotency-Key</c> header (a GUID). 201. A job that has an invoice that is not void
		/// answers 409 <c>JobHasInvoice</c> unless <c>ConfirmAnother</c> is true.
		/// </summary>
		[Idempotent]
		[HttpPost("/api/jobs/{id:int}/invoice")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateInvoiceFromJob([FromRoute] int id, [FromBody] InvoiceFromJobDto body, CancellationToken cancellationToken)
		{
			var result = await mInvoices.CreateFromJobAsync(CompanyId, UserId, id, body.ConfirmAnother, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>Up to 20 jobs that can be invoiced, highest number first. <c>search</c>: number, title, contact, company.</summary>
		[HttpGet("/api/jobs/invoiceable")]
		[ProducesResponseType(typeof(InvoiceableJobListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetInvoiceableJobs([FromQuery] string? search, CancellationToken cancellationToken)
		{
			return Ok(await mInvoices.InvoiceableJobsAsync(CompanyId, search, cancellationToken));
		}

		/// <summary>Records a payment against an issued invoice. Needs an <c>Idempotency-Key</c> header (a GUID): a resent payment is not recorded twice. 201 with the invoice. More than the balance answers 409 <c>AmountExceedsBalance</c>.</summary>
		[Idempotent]
		[HttpPost("/api/billing/invoices/{id:int}/payments")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> RecordPayment([FromRoute] int id, [FromBody] PaymentCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mPayments.RecordAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		/// <summary>Voids a payment (the reason is required): its amount returns to the balance. A payment of a closed or void invoice cannot be voided (409 <c>InvoiceStatusChanged</c>).</summary>
		[HttpPost("/api/billing/invoices/{id:int}/payments/{paymentId:int}/void")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> VoidPayment([FromRoute] int id, [FromRoute] int paymentId, [FromBody] InvoiceReasonDto body, CancellationToken cancellationToken)
		{
			var result = await mPayments.VoidAsync(CompanyId, UserId, id, paymentId, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Removes or applies the sales tax of a draft, sets its tax address, or takes the Sales Tax settings for an older draft.</summary>
		[HttpPost("/api/billing/invoices/{id:int}/sales-tax")]
		[ProducesResponseType(typeof(InvoiceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ChangeInvoiceSalesTax([FromRoute] int id, [FromBody] InvoiceTaxActionDto body, CancellationToken cancellationToken)
		{
			var result = await mInvoices.ChangeSalesTaxAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>The figures a save of the draft would give. Saves nothing.</summary>
		[HttpPost("/api/billing/invoices/{id:int}/sales-tax/preview")]
		[ProducesResponseType(typeof(InvoiceTaxPreviewResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PreviewInvoiceSalesTax([FromRoute] int id, [FromBody] InvoiceTaxPreviewDto body, CancellationToken cancellationToken)
		{
			var result = await mInvoices.PreviewSalesTaxAsync(CompanyId, id, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(InvoiceResult<T> result) => result.Outcome switch
		{
			InvoiceOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(InvoiceOutcome.NoCompany), "You are not in a company."),
			InvoiceOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", result.Message ?? "Some fields are not valid.", Fields(result)),
			InvoiceOutcome.InvalidBuyer => FailFields(StatusCodes.Status400BadRequest, nameof(InvoiceOutcome.InvalidBuyer), result.Message ?? "That customer is not available.",
				new Dictionary<string, string[]> { ["BuyerCompanyId"] = [result.Message ?? "Choose one of your active accounts."] }),
			InvoiceOutcome.InvalidContact => FailFields(StatusCodes.Status400BadRequest, nameof(InvoiceOutcome.InvalidContact), "That contact is not available.",
				new Dictionary<string, string[]> { ["BuyerContactUserId"] = ["Choose a person of that account from your contacts."] }),
			InvoiceOutcome.InvalidProduct => FailFields(StatusCodes.Status400BadRequest, nameof(InvoiceOutcome.InvalidProduct), "A product is not available.", Fields(result)),
			InvoiceOutcome.InvoiceNotFound => Fail(StatusCodes.Status404NotFound, nameof(InvoiceOutcome.InvoiceNotFound), "There is no such invoice."),
			InvoiceOutcome.PaymentNotFound => Fail(StatusCodes.Status404NotFound, nameof(InvoiceOutcome.PaymentNotFound), "There is no such payment on this invoice."),
			InvoiceOutcome.OrderNotFound => Fail(StatusCodes.Status404NotFound, nameof(InvoiceOutcome.OrderNotFound), "There is no such order."),
			InvoiceOutcome.InvoiceStatusChanged => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.InvoiceStatusChanged), "The status of this invoice has changed. Reload it and try again."),
			InvoiceOutcome.InvoiceChanged => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.InvoiceChanged), "This invoice was changed by someone else. Reload it and try again."),
			InvoiceOutcome.InvoiceHasPayments => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.InvoiceHasPayments), "This invoice has payments. Void them first, or close the invoice."),
			InvoiceOutcome.AmountExceedsBalance => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.AmountExceedsBalance), "The amount is more than the balance of the invoice."),
			InvoiceOutcome.PaymentStatusChanged => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.PaymentStatusChanged), "This payment is already void."),
			InvoiceOutcome.ReturnPayment => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.ReturnPayment), "This entry comes from a return and cannot be voided."),
			InvoiceOutcome.PaymentReturned => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.PaymentReturned), "A return gave this money back, so the payment cannot be voided."),
			InvoiceOutcome.OrderAlreadyInvoiced => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.OrderAlreadyInvoiced), "This order already has an invoice."),
			InvoiceOutcome.OrderStatusChanged => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.OrderStatusChanged), "The status of this order has changed. Reload it and try again."),
			InvoiceOutcome.OrderNothingToInvoice => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.OrderNothingToInvoice), "This order has no one-time line to invoice."),
			InvoiceOutcome.JobNotFound => Fail(StatusCodes.Status404NotFound, nameof(InvoiceOutcome.JobNotFound), "There is no such job."),
			InvoiceOutcome.JobStep => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.JobStep), result.Message ?? "This job cannot be invoiced now."),
			InvoiceOutcome.SalesTaxStateUnknown => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.SalesTaxStateUnknown), "The state for sales tax is not known. Choose it, or issue without sales tax."),
			InvoiceOutcome.SalesTaxCannotApply => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.SalesTaxCannotApply), result.Message ?? "Sales tax cannot be applied."),
			InvoiceOutcome.JobHasInvoice => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.JobHasInvoice), result.Message ?? "This job already has an invoice."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private static Dictionary<string, string[]> Fields<T>(InvoiceResult<T> result) => result.Errors?.ToDictionary(e => e.Key, e => e.Value) ?? [];

		private readonly IInvoicesService mInvoices;
		private readonly IInvoicePaymentsService mPayments;
	}
}
