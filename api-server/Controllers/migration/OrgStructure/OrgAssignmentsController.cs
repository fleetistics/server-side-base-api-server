using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.OrgStructure
{
	/// <summary>
	/// Role assignments (user, unit, role) of the caller's company, the caller's main unit path and the members who can be given a role. Any member of the company may
	/// read and write; every query is scoped to the CompanyId of the token, and who sees the page is decided by the menu rights.
	/// Errors: 404 <c>OrgUnitNotFound</c>, <c>AssignmentNotFound</c>; 400 <c>OrgUnitInactive</c> (errors.OrgUnitId), <c>UserNotMember</c> (errors.UserId),
	/// <c>RoleLevelMismatch</c> (errors.OrgUnitId), <c>ValidationFailed</c>; 409 <c>AssignmentExists</c>, <c>LastSystemAdmin</c>, <c>OrgAssignmentChanged</c>.
	/// </summary>
	public class OrgAssignmentsController : AuthAPIController
	{
		public OrgAssignmentsController(IOrgAssignmentsService assignments)
		{
			mAssignments = assignments;
		}

		/// <summary>The company's assignments, with each user's name and e-mail and whether they are still an active member (<c>IsUserActive</c>).</summary>
		[HttpGet("/api/org/assignments")]
		[ProducesResponseType(typeof(List<OrgAssignmentDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOrgAssignments(CancellationToken cancellationToken)
		{
			return Ok(await mAssignments.ListAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>Gives a user a role at a unit. The user's first row becomes their main row. A repeated request answers 409 AssignmentExists.</summary>
		[HttpPost("/api/org/assignments")]
		[ProducesResponseType(typeof(OrgAssignmentDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateOrgAssignment([FromBody] OrgAssignmentCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mAssignments.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == OrgAssignmentOutcome.Done ? Created($"/api/org/assignments/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Message);
		}

		/// <summary>Removes an assignment. When it was the user's main row, their oldest remaining row becomes main. The company's last System Admin row cannot be removed.</summary>
		[HttpDelete("/api/org/assignments/{assignmentId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeleteOrgAssignment([FromRoute] int assignmentId, CancellationToken cancellationToken)
		{
			var outcome = await mAssignments.DeleteAsync(CompanyId, UserId, assignmentId, cancellationToken);
			return outcome == OrgAssignmentOutcome.Done ? NoContent() : Failure(outcome, null);
		}

		/// <summary>The path from the root to the caller's main unit, root first. An empty list when the caller has no main row.</summary>
		[HttpGet("/api/org/me")]
		[ProducesResponseType(typeof(List<OrgPathItemDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyOrgPath(CancellationToken cancellationToken)
		{
			return Ok(await mAssignments.GetMyPathAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>The active members of the company who can be given a role (the same rule the create answers UserNotMember by), by display name.</summary>
		[HttpGet("/api/org/members")]
		[ProducesResponseType(typeof(List<OrgMemberDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOrgMembers(CancellationToken cancellationToken)
		{
			return Ok(await mAssignments.ListMembersAsync(CompanyId, UserId, cancellationToken));
		}

		private ObjectResult Failure(OrgAssignmentOutcome outcome, string? message)
		{
			ObjectResult Field(int status, string code, string field, string text) =>
				FailFields(status, code, message ?? text, new Dictionary<string, string[]> { [field] = [message ?? text] });
			return outcome switch
			{
				OrgAssignmentOutcome.UnitNotFound => Fail(StatusCodes.Status404NotFound, "OrgUnitNotFound", message ?? "There is no such organization unit."),
				OrgAssignmentOutcome.UnitInactive => Field(StatusCodes.Status400BadRequest, "OrgUnitInactive", "OrgUnitId", "A role cannot be given at an inactive unit."),
				OrgAssignmentOutcome.UserNotMember => Field(StatusCodes.Status400BadRequest, nameof(OrgAssignmentOutcome.UserNotMember), "UserId", "That user is not an active member of your company."),
				OrgAssignmentOutcome.RoleLevelMismatch => Field(StatusCodes.Status400BadRequest, nameof(OrgAssignmentOutcome.RoleLevelMismatch), "OrgUnitId", "An admin role can only be placed at its own level."),
				OrgAssignmentOutcome.AssignmentExists => Fail(StatusCodes.Status409Conflict, nameof(OrgAssignmentOutcome.AssignmentExists), message ?? "That user already has this role at this unit."),
				OrgAssignmentOutcome.AssignmentNotFound => Fail(StatusCodes.Status404NotFound, nameof(OrgAssignmentOutcome.AssignmentNotFound), message ?? "There is no such role assignment."),
				OrgAssignmentOutcome.LastSystemAdmin => Fail(StatusCodes.Status409Conflict, nameof(OrgAssignmentOutcome.LastSystemAdmin), message ?? "At least one System Admin is required."),
				OrgAssignmentOutcome.Changed => Fail(StatusCodes.Status409Conflict, "OrgAssignmentChanged", message ?? "The role assignments changed while you were saving. Reload and try again."),
				OrgAssignmentOutcome.NotAllowed => Fail(StatusCodes.Status403Forbidden, "OrgChangeNotAllowed", message ?? "Only a System Admin of the organization can change it."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IOrgAssignmentsService mAssignments;
	}
}
