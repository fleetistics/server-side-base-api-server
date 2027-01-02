using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.AccountManagement
{
	/// <summary>
	/// Purchase orders, the application access fee and reactivation of the accounts of the caller's book (SiteOwner only), and what a customer reads about its own account. Errors: 400
	/// <c>ValidationFailed</c>; 403 <c>NotSiteOwner</c>; 404 <c>AccountNotFound</c>; 409 <c>AccountChanged</c>, <c>FeeStartCountChanged</c> (errors.Count holds the new number), <c>AccountStatus</c>.
	/// </summary>
	public class AccountPaymentsController(IAccountPaymentsService payments) : AuthAPIController
	{
		private const string Route = "/api/company-accounts/{companyId:int}";

		private PaymentCaller Caller => new(UserId, CompanyId, SessionId);

		[HttpGet(Route + "/payment-settings")]
		[ProducesResponseType(typeof(PaymentSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetPaymentSettings([FromRoute] int companyId, CancellationToken cancellationToken) =>
			Answer(await payments.GetAsync(CompanyId, companyId, cancellationToken));

		[HttpPut(Route + "/payment-settings")]
		[ProducesResponseType(typeof(PaymentSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutPaymentSettings([FromRoute] int companyId, [FromBody] PaymentSettingsPutDto body, CancellationToken cancellationToken) =>
			Answer(await payments.SaveAsync(Caller, companyId, body, cancellationToken));

		[HttpPost(Route + "/reactivate")]
		[ProducesResponseType(typeof(PaymentSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReactivateAccount([FromRoute] int companyId, CancellationToken cancellationToken) =>
			Answer(await payments.ReactivateAsync(Caller, companyId, cancellationToken));

		[HttpGet("/api/company-accounts/fee-start")]
		[ProducesResponseType(typeof(FeeStartPreviewDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetFeeStart(CancellationToken cancellationToken) => Answer(await payments.FeeStartPreviewAsync(CompanyId, cancellationToken));

		[HttpPost("/api/company-accounts/fee-start")]
		[ProducesResponseType(typeof(FeeStartPreviewDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> StartFee([FromBody] FeeStartDto body, CancellationToken cancellationToken) => Answer(await payments.StartFeeAsync(Caller, body, cancellationToken));

		[HttpGet("/api/companies/current/payment-settings")]
		[ProducesResponseType(typeof(MyPaymentSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyPaymentSettings(CancellationToken cancellationToken) => Ok(await payments.MineAsync(CompanyId, cancellationToken));

		private IActionResult Answer<T>(PaymentResult<T> result) => result.Outcome switch
		{
			PaymentOutcome.Done => Ok(result.Value),
			PaymentOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the highlighted fields.", result.Errors!),
			PaymentOutcome.NotSiteOwner => Fail(StatusCodes.Status403Forbidden, nameof(PaymentOutcome.NotSiteOwner), "Only the operator can manage customer accounts."),
			PaymentOutcome.AccountNotFound => Fail(StatusCodes.Status404NotFound, nameof(PaymentOutcome.AccountNotFound), "That company is not in your account list."),
			PaymentOutcome.AccountChanged => Fail(StatusCodes.Status409Conflict, nameof(PaymentOutcome.AccountChanged), "Someone else changed these settings. Reload and try again."),
			PaymentOutcome.FeeStartCountChanged => FailFields(StatusCodes.Status409Conflict, nameof(PaymentOutcome.FeeStartCountChanged), "The number of accounts changed. Check it and confirm again.",
				new Dictionary<string, string[]> { ["Count"] = [((result.Value as FeeStartPreviewDto)?.Count ?? 0).ToString()] }),
			PaymentOutcome.AccountStatus => Fail(StatusCodes.Status409Conflict, nameof(PaymentOutcome.AccountStatus), "Only a suspended account can be reactivated."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
