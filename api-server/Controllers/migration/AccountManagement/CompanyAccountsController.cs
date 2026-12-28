using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.AccountManagement
{
	/// <summary>
	/// The operator's book of customer accounts (Portal Admin > Accounting > Account Status). Only a caller whose company has level SiteOwner may call; every other caller gets 403 <c>NotSiteOwner</c>, reads included.
	/// The book is the caller's own (<c>OwnerCompanyId</c> is the CompanyId of the token, never taken from the request). Org scope does not apply: accounts are whole companies.
	/// Errors: 400 <c>ValidationFailed</c> (Search, Status, Page, PageSize, Limit, CompanyId), 400 <c>AccountCompanyNotFound</c>, 400 <c>NotAnAccountCompany</c>, 403 <c>NotSiteOwner</c>, 409 <c>AccountAlreadyExists</c>.
	/// </summary>
	public class CompanyAccountsController : AuthAPIController
	{
		public CompanyAccountsController(ICompanyAccountsService accounts)
		{
			mAccounts = accounts;
		}

		/// <summary>
		/// One page of the caller's book, by name (<c>descending</c> flips it), with the counts of the whole book (they ignore the search and the tab).
		/// <c>status</c> is all (default), active, at-risk or suspended; at-risk answers an empty page until invoices exist. Search is a case-insensitive contains on the name or the account number.
		/// </summary>
		[HttpGet("/api/company-accounts")]
		[ProducesResponseType(typeof(CompanyAccountListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetCompanyAccounts([FromQuery] CompanyAccountListQuery query, CancellationToken cancellationToken)
		{
			var result = await mAccounts.ListAsync(CompanyId, query, cancellationToken);
			return result.Outcome == CompanyAccountOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Companies of kind Account that can be added: not in the caller's book, not the caller's own, not the public company. At most <c>limit</c> by name; <c>HasMore</c> says whether more match.</summary>
		[HttpGet("/api/company-accounts/candidates")]
		[ProducesResponseType(typeof(CompanyAccountCandidateListDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> FindAccountCandidates([FromQuery] CompanyAccountCandidateQuery query, CancellationToken cancellationToken)
		{
			var result = await mAccounts.FindCandidatesAsync(CompanyId, query, cancellationToken);
			return result.Outcome == CompanyAccountOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>
		/// Adds a company to the caller's book. In the same transaction it links the company into the caller's Contacts, only when the company has no contact owner yet; the answer says what happened to the link.
		/// Nothing about the company itself changes.
		/// </summary>
		[HttpPost("/api/company-accounts")]
		[ProducesResponseType(typeof(CompanyAccountAddedDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> AddCompanyAccount([FromBody] CompanyAccountAddDto body, CancellationToken cancellationToken)
		{
			var result = await mAccounts.AddAsync(CompanyId, body.CompanyId, cancellationToken);
			return result.Outcome == CompanyAccountOutcome.Done ? Created($"/api/company-accounts/{result.Value!.Account.CompanyId}", result.Value) : Failure(result.Outcome);
		}

		/// <summary>The billing settings (tax exempt, discount percent, payment terms) of one account of the caller's book, with the <c>Version</c> to send back. 404 <c>AccountNotFound</c> when the company is not in the book.</summary>
		[HttpGet("/api/company-accounts/{companyId:int}/billing-settings")]
		[ProducesResponseType(typeof(AccountBillingSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetBillingSettings([FromRoute] int companyId, CancellationToken cancellationToken)
		{
			var result = await mAccounts.GetBillingSettingsAsync(CompanyId, companyId, cancellationToken);
			return result.Outcome == CompanyAccountOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Replaces the billing settings of an account. The body carries the <c>Version</c> loaded (required); a different one answers 409 <c>AccountChanged</c>. 200 with the settings and the new Version.</summary>
		[HttpPut("/api/company-accounts/{companyId:int}/billing-settings")]
		[ProducesResponseType(typeof(AccountBillingSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutBillingSettings([FromRoute] int companyId, [FromBody] AccountBillingSettingsPutDto body, CancellationToken cancellationToken)
		{
			var result = await mAccounts.PutBillingSettingsAsync(CompanyId, companyId, body, cancellationToken);
			return result.Outcome == CompanyAccountOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		private ObjectResult Failure(CompanyAccountOutcome outcome) => outcome switch
		{
			CompanyAccountOutcome.NotSiteOwner => Fail(StatusCodes.Status403Forbidden, nameof(CompanyAccountOutcome.NotSiteOwner), "Only the operator can manage customer accounts."),
			CompanyAccountOutcome.AccountCompanyNotFound => FieldFail(StatusCodes.Status400BadRequest, nameof(CompanyAccountOutcome.AccountCompanyNotFound), "There is no such company."),
			CompanyAccountOutcome.NotAnAccountCompany => FieldFail(StatusCodes.Status400BadRequest, nameof(CompanyAccountOutcome.NotAnAccountCompany), "That company is not a customer account you can add."),
			CompanyAccountOutcome.AccountAlreadyExists => FieldFail(StatusCodes.Status409Conflict, nameof(CompanyAccountOutcome.AccountAlreadyExists), "That account is already in your list."),
			CompanyAccountOutcome.AccountNotFound => Fail(StatusCodes.Status404NotFound, nameof(CompanyAccountOutcome.AccountNotFound), "That company is not in your account list."),
			CompanyAccountOutcome.AccountChanged => Fail(StatusCodes.Status409Conflict, nameof(CompanyAccountOutcome.AccountChanged), "Someone else changed these settings. Reload and try again."),
			CompanyAccountOutcome.DemoCompany => FieldFail(StatusCodes.Status409Conflict, nameof(CompanyAccountOutcome.DemoCompany), "This is a demo company."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private ObjectResult FieldFail(int status, string code, string detail) =>
			FailFields(status, code, detail, new Dictionary<string, string[]> { ["CompanyId"] = [detail] });

		private readonly ICompanyAccountsService mAccounts;
	}
}
