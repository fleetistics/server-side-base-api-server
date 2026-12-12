using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// Quick Order, for buyers: a member of a company that is in a seller's account book asks for one product. The seller comes from the caller's own book rows, never from the seller scope of the token.
	/// A company in no book (or a suspended or archived one) gets 403 <c>NotAnAccount</c>, also for a <c>SellerCompanyId</c> that is not one of its books. The only effect is one draft quote in the seller's books.
	/// Errors: 400 <c>ValidationFailed</c>, 400 <c>InvalidProduct</c> (ProductId), 403 <c>NotAnAccount</c>, 409 <c>QuickOrderLimit</c>.
	/// </summary>
	public class QuickOrderController : AuthAPIController
	{
		public QuickOrderController(IQuickOrderService quickOrder)
		{
			mQuickOrder = quickOrder;
		}

		/// <summary>The seller (the oldest book, or <c>sellerCompanyId</c>), the buyer-safe retail catalog and the caller's contact details. Never carries wholesale prices or vendor data.</summary>
		[HttpGet("/api/billing/quick-order")]
		[ProducesResponseType(typeof(QuickOrderContextDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetContext([FromQuery] int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var result = await mQuickOrder.GetContextAsync(CompanyId, UserId, sellerCompanyId, cancellationToken);
			return result.Outcome == OrderOutcome.Done ? Ok(result.Value) : Failure(result);
		}

		/// <summary>
		/// Submits one request: a draft quote with one line at the catalog price, flagged as a customer request, in the seller's books. Needs an <c>Idempotency-Key</c> header (a GUID).
		/// 201 with the quote number and the seller's name only.
		/// </summary>
		[Idempotent]
		[HttpPost("/api/billing/quick-order")]
		[ProducesResponseType(typeof(QuickOrderResultDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> Submit([FromBody] QuickOrderCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mQuickOrder.SubmitAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == OrderOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result);
		}

		private ObjectResult Failure<T>(OrderResult<T> result) => result.Outcome switch
		{
			OrderOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", Fields(result)),
			OrderOutcome.InvalidProduct => FailFields(StatusCodes.Status400BadRequest, nameof(OrderOutcome.InvalidProduct), "That product is not available.", Fields(result)),
			OrderOutcome.NotAnAccount => Fail(StatusCodes.Status403Forbidden, nameof(OrderOutcome.NotAnAccount), "Your company is not a customer account of any seller."),
			OrderOutcome.QuickOrderLimit => Fail(StatusCodes.Status409Conflict, nameof(OrderOutcome.QuickOrderLimit), "You already have the most open requests this seller accepts. Wait for them to be handled."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};

		private static Dictionary<string, string[]> Fields<T>(OrderResult<T> result) => result.Errors?.ToDictionary(e => e.Key, e => e.Value) ?? [];

		private readonly IQuickOrderService mQuickOrder;
	}
}
