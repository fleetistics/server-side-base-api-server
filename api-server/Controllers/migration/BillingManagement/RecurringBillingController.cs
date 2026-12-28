using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// Recurring billing of the caller's company (the seller): the run, and the charges of an order. Any member may call; every query is scoped to the CompanyId of the token.
	/// Errors: 400 <c>ValidationFailed</c> (Month); 404 <c>OrderNotFound</c>, <c>ChargeNotFound</c>; 409 <c>ChargeStatusChanged</c>.
	/// </summary>
	public class RecurringBillingController : AuthAPIController
	{
		public RecurringBillingController(IRecurringBillingService recurring)
		{
			mRecurring = recurring;
		}

		/// <summary>
		/// Bills the due charges of a month: one draft invoice per buyer, at most 200 buyers per call. Call again while <c>HasMore</c> is true. A month of a charge is billed once, so a second call creates nothing.
		/// <c>Month</c> is any day of the month, not after the current month.
		/// </summary>
		[HttpPost("/api/billing/recurring/run")]
		[ProducesResponseType(typeof(RecurringRunResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> Run([FromBody] RecurringRunDto body, CancellationToken cancellationToken)
		{
			var result = await mRecurring.RunAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>The invoices a run of <c>month</c> would make now (any day of the month, not after the current month), for at most 200 buyers. Writes nothing.</summary>
		[HttpGet("/api/billing/recurring/preview")]
		[ProducesResponseType(typeof(RecurringPreviewDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> Preview([FromQuery] RecurringRunDto query, CancellationToken cancellationToken)
		{
			var result = await mRecurring.PreviewAsync(CompanyId, query.Month, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>The recurring charges of an order, with the last month billed.</summary>
		[HttpGet("/api/billing/orders/{id:int}/charges")]
		[ProducesResponseType(typeof(List<RecurringChargeDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetCharges([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mRecurring.ListChargesAsync(CompanyId, id, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Stops a charge from the current month on (months already billed stay). A stopped charge answers 409 <c>ChargeStatusChanged</c>.</summary>
		[HttpPost("/api/billing/recurring/charges/{id:int}/stop")]
		[ProducesResponseType(typeof(RecurringChargeDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> Stop([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mRecurring.StopAsync(CompanyId, id, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>Resumes a stopped charge. An active charge answers 409 <c>ChargeStatusChanged</c>.</summary>
		[HttpPost("/api/billing/recurring/charges/{id:int}/resume")]
		[ProducesResponseType(typeof(RecurringChargeDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> Resume([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mRecurring.ResumeAsync(CompanyId, id, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(InvoiceResult<T> result) => result.Outcome switch
		{
			InvoiceOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", result.Errors?.ToDictionary(e => e.Key, e => e.Value) ?? []),
			InvoiceOutcome.OrderNotFound => Fail(StatusCodes.Status404NotFound, nameof(InvoiceOutcome.OrderNotFound), "There is no such order."),
			InvoiceOutcome.ChargeNotFound => Fail(StatusCodes.Status404NotFound, nameof(InvoiceOutcome.ChargeNotFound), "There is no such recurring charge."),
			InvoiceOutcome.ChargeStatusChanged => Fail(StatusCodes.Status409Conflict, nameof(InvoiceOutcome.ChargeStatusChanged), "The status of this charge has changed. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private readonly IRecurringBillingService mRecurring;
	}
}
