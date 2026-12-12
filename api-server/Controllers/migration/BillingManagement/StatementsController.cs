using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The statement of a buyer account of the caller's company (the seller). Any member may call; the portal reaches it from Account Status, which is for operators.
	/// Errors: 400 <c>ValidationFailed</c> (Month), <c>NoCompany</c>; 404 <c>AccountNotFound</c> (the buyer is not in the seller's book).
	/// </summary>
	public class StatementsController : AuthAPIController
	{
		public StatementsController(IStatementsService statements)
		{
			mStatements = statements;
		}

		/// <summary>The month's statement of one buyer: opening balance, invoices, payments and write-offs with a running balance, closing balance and aging. <c>month</c> is any day (<c>yyyy-MM-dd</c>), default the current month, not after it.</summary>
		[HttpGet("/api/billing/statements/{buyerCompanyId:int}")]
		[ProducesResponseType(typeof(StatementDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetStatement([FromRoute] int buyerCompanyId, [FromQuery] DateOnly? month, CancellationToken cancellationToken)
		{
			var result = await mStatements.GetAsync(CompanyId, buyerCompanyId, month, cancellationToken);
			return result.Outcome == InvoiceOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(InvoiceResult<T> result) => result.Outcome switch
		{
			InvoiceOutcome.NoCompany => Fail(StatusCodes.Status400BadRequest, nameof(InvoiceOutcome.NoCompany), "You are not in a company."),
			InvoiceOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", result.Errors?.ToDictionary(e => e.Key, e => e.Value) ?? []),
			InvoiceOutcome.AccountNotFound => Fail(StatusCodes.Status404NotFound, nameof(InvoiceOutcome.AccountNotFound), "That account is not in your book."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private readonly IStatementsService mStatements;
	}
}
