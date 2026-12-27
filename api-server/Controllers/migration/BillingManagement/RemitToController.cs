using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The remit-to details of the caller's company (the seller), printed on its invoices. Any member may read and write.
	/// Errors: 400 <c>ValidationFailed</c> (Payee, Address, Phone, Email, Note); 409 <c>RemitToChanged</c>.
	/// </summary>
	public class RemitToController : AuthAPIController
	{
		public RemitToController(IRemitToService remitTo)
		{
			mRemitTo = remitTo;
		}

		/// <summary>The stored details; empty with Version 0 when there are none.</summary>
		[HttpGet("/api/billing/remit-to")]
		[ProducesResponseType(typeof(RemitToDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRemitTo(CancellationToken cancellationToken)
		{
			return Ok(await mRemitTo.GetAsync(CompanyId, cancellationToken));
		}

		/// <summary>Stores the details. Bank account and routing numbers are refused. <c>Version</c> is the one read, 0 the first time.</summary>
		[HttpPut("/api/billing/remit-to")]
		[ProducesResponseType(typeof(RemitToDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutRemitTo([FromBody] RemitToPutDto body, CancellationToken cancellationToken)
		{
			var result = await mRemitTo.SaveAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome switch
			{
				RemitToOutcome.Done => Ok(result.Value),
				RemitToOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Some fields are not valid.", result.Errors!),
				_ => Fail(StatusCodes.Status409Conflict, "RemitToChanged", "These details were changed by someone else. Reload them and try again."),
			};
		}

		private readonly IRemitToService mRemitTo;
	}
}
