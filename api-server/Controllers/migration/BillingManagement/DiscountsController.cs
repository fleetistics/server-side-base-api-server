using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The promotion codes and account credits a company gives its customers. Any member of the company may read and write; every query is scoped to the CompanyId of the token as the seller.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>CodeNotFound</c>, <c>CreditNotFound</c>; 409 <c>CodeChanged</c>, <c>CodeTaken</c>, <c>CodeLocked</c>, <c>CreditChanged</c>, <c>CreditInUse</c>.
	/// </summary>
	public class DiscountsController : AuthAPIController
	{
		public DiscountsController(IDiscountsService discounts)
		{
			mDiscounts = discounts;
		}

		[HttpGet("/api/billing/discounts/codes")]
		[ProducesResponseType(typeof(PromotionCodeListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetPromotionCodes(CancellationToken cancellationToken) => Ok(await mDiscounts.ListCodesAsync(CompanyId, cancellationToken));

		[HttpPost("/api/billing/discounts/codes")]
		[Idempotent]
		[ProducesResponseType(typeof(PromotionCodeDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreatePromotionCode([FromBody] PromotionCodeWriteDto body, CancellationToken cancellationToken)
		{
			var result = await mDiscounts.CreateCodeAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == DiscountOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result.Outcome, result.Errors, result.Code);
		}

		[HttpPut("/api/billing/discounts/codes/{id:int}")]
		[ProducesResponseType(typeof(PromotionCodeDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdatePromotionCode([FromRoute] int id, [FromBody] PromotionCodeWriteDto body, CancellationToken cancellationToken)
		{
			var result = await mDiscounts.UpdateCodeAsync(CompanyId, id, body, cancellationToken);
			return result.Outcome == DiscountOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Code);
		}

		[HttpPut("/api/billing/discounts/codes/{id:int}/active")]
		[ProducesResponseType(typeof(PromotionCodeDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetPromotionCodeActive([FromRoute] int id, [FromBody] PromotionActiveDto body, CancellationToken cancellationToken)
		{
			var result = await mDiscounts.SetCodeActiveAsync(CompanyId, id, body, cancellationToken);
			return result.Outcome == DiscountOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Code);
		}

		[HttpGet("/api/billing/discounts/credits")]
		[ProducesResponseType(typeof(List<AccountCreditDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetAccountCredits(CancellationToken cancellationToken) => Ok(await mDiscounts.ListCreditsAsync(CompanyId, cancellationToken));

		[HttpPost("/api/billing/discounts/credits")]
		[Idempotent]
		[ProducesResponseType(typeof(AccountCreditDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateAccountCredit([FromBody] AccountCreditCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mDiscounts.CreateCreditAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == DiscountOutcome.Done ? StatusCode(StatusCodes.Status201Created, result.Value) : Failure(result.Outcome, result.Errors, result.Code);
		}

		[HttpPut("/api/billing/discounts/credits/{id:int}/void")]
		[ProducesResponseType(typeof(AccountCreditDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> VoidAccountCredit([FromRoute] int id, [FromBody] AccountCreditVoidDto body, CancellationToken cancellationToken)
		{
			var result = await mDiscounts.VoidCreditAsync(CompanyId, UserId, id, body, cancellationToken);
			return result.Outcome == DiscountOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Code);
		}

		[HttpGet("/api/billing/discounts/accounts")]
		[ProducesResponseType(typeof(CreditAccountListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCreditAccounts([FromQuery] string? search, CancellationToken cancellationToken) => Ok(await mDiscounts.FindAccountsAsync(CompanyId, search, cancellationToken));

		private ObjectResult Failure(DiscountOutcome outcome, Dictionary<string, string[]>? errors, string? code) => outcome switch
		{
			DiscountOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", errors!),
			DiscountOutcome.CodeNotFound => Fail(StatusCodes.Status404NotFound, nameof(DiscountOutcome.CodeNotFound), "That code does not exist."),
			DiscountOutcome.CodeChanged => Fail(StatusCodes.Status409Conflict, nameof(DiscountOutcome.CodeChanged), "Someone else changed this code."),
			DiscountOutcome.CodeTaken => FailFields(StatusCodes.Status409Conflict, nameof(DiscountOutcome.CodeTaken), $"{code} already exists.",
				new Dictionary<string, string[]> { ["Code"] = [$"{code} already exists."] }),
			DiscountOutcome.CodeLocked => Fail(StatusCodes.Status409Conflict, nameof(DiscountOutcome.CodeLocked),
				"This code was used on a quote, so its discount can't change. You can still change the dates, the limit and the note."),
			DiscountOutcome.CreditNotFound => Fail(StatusCodes.Status404NotFound, nameof(DiscountOutcome.CreditNotFound), "That credit does not exist."),
			DiscountOutcome.CreditChanged => Fail(StatusCodes.Status409Conflict, nameof(DiscountOutcome.CreditChanged), "Someone else changed this credit."),
			DiscountOutcome.CreditInUse => Fail(StatusCodes.Status409Conflict, nameof(DiscountOutcome.CreditInUse), "Part of this credit is used or set aside, so it cannot be voided."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IDiscountsService mDiscounts;
	}
}
