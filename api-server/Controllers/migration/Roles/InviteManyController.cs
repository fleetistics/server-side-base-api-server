using api_server.Controllers.Base;
using api_server.Controllers.Join.Services;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.RoleGuards
{
	/// <summary>Several invitations to the caller's company in one send. Who may call it is as for one invitation (CompanyJoinController).</summary>
	public class InviteManyController(IInviteManyService invites) : AuthAPIController
	{
		/// <summary>At most 50 addresses; each gets its own result, "Invited" does not mean the email went out. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/company/join/invitations/batch")]
		[Idempotent]
		[ProducesResponseType(typeof(InviteManyResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> InviteMany([FromBody] InviteManyDto body, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			var (outcome, result) = await invites.InviteAsync(companyId, UserId, body, Request.Headers.Origin.FirstOrDefault(), cancellationToken);
			return outcome switch
			{
				JoinOutcome.Done => Ok(result),
				JoinOutcome.RoleNotAllowed => Problem(title: "Unknown role", detail: "The role is not one this company can use.", statusCode: StatusCodes.Status400BadRequest),
				JoinOutcome.GroupNotAllowed => Problem(title: "Unknown group", detail: "The group is not one of this company's.", statusCode: StatusCodes.Status400BadRequest),
				_ => throw new InvalidOperationException("Unhandled outcome"),
			};
		}
	}
}
