using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The billing contact of the caller's company (the buyer), used on invoices issued to it from now on. Any member may read and write. No card or bank account number is accepted.
	/// Errors: 400 <c>ValidationFailed</c> (Name, Email, Phone, Address, PurchaseOrderNumber); 409 <c>BillingContactChanged</c>.
	/// </summary>
	public class BuyerContactController : AuthAPIController
	{
		public BuyerContactController(IBuyerContactService contacts)
		{
			mContacts = contacts;
		}

		/// <summary>The stored contact; empty with Version 0 when there is none.</summary>
		[HttpGet("/api/billing/purchases/billing-contact")]
		[ProducesResponseType(typeof(BuyerContactDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetBillingContact(CancellationToken cancellationToken) => Ok(await mContacts.GetAsync(CompanyId, cancellationToken));

		/// <summary>Stores the contact. <c>Version</c> is the one read, 0 the first time.</summary>
		[HttpPut("/api/billing/purchases/billing-contact")]
		[ProducesResponseType(typeof(BuyerContactDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutBillingContact([FromBody] BuyerContactPutDto body, CancellationToken cancellationToken)
		{
			var result = await mContacts.SaveAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome switch
			{
				BuyerContactOutcome.Done => Ok(result.Value),
				BuyerContactOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", result.Errors!),
				_ => Fail(StatusCodes.Status409Conflict, "BillingContactChanged", "The billing contact was changed by someone else. Reload it and try again."),
			};
		}

		private readonly IBuyerContactService mContacts;
	}
}
