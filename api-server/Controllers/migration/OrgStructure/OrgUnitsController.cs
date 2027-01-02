using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.OrgStructure
{
	/// <summary>
	/// The organization tree (Corporate, Division, Region, Branch) of the caller's company. Any member of the company may read and write; every query is scoped to
	/// the CompanyId of the token, and who sees the page is decided by the menu rights.
	/// Errors: 404 <c>OrgUnitNotFound</c>; 400 <c>RootLocked</c>, <c>ParentRequired</c>, <c>ParentNotFound</c>, <c>ParentLevelTooLow</c>, <c>ParentInactive</c>,
	/// <c>ParentIsDescendant</c> (errors.ParentId), <c>ChildLevelTooHigh</c> (errors.LevelId), <c>ValidationFailed</c>; 409 <c>RootExists</c>, <c>HasChildren</c>,
	/// <c>NameTaken</c> (errors.Name), <c>CodeTaken</c> (errors.Code), <c>OrgUnitChanged</c>,
	/// <c>HasMembers</c> (the unit has role assignments), <c>HasAssets</c> (the unit holds assets), <c>HasStock</c> (the unit holds stock items), <c>HasTransfers</c> (the unit is named in a transfer or loan), <c>AssetsNeedBranch</c> (errors.LevelId: a unit that holds assets stays a Branch), <c>HasAdminAssignments</c> (errors.LevelId: an admin role keeps the unit's level).
	/// </summary>
	public class OrgUnitsController : AuthAPIController
	{
		public OrgUnitsController(IOrgUnitsService orgUnits)
		{
			mOrgUnits = orgUnits;
		}

		/// <summary>The company's units, flat (the client builds the tree), inactive ones included.</summary>
		[HttpGet("/api/org/units")]
		[ProducesResponseType(typeof(List<OrgUnitDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOrgUnits(CancellationToken cancellationToken)
		{
			return Ok(await mOrgUnits.ListAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>Creates the root (no ParentId, level Corporate) when the company has no unit, otherwise a child. A repeated request answers 409 NameTaken or RootExists.</summary>
		[HttpPost("/api/org/units")]
		[ProducesResponseType(typeof(OrgUnitDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateOrgUnit([FromBody] OrgUnitCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mOrgUnits.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == OrgOutcome.Done ? Created($"/api/org/units/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Message);
		}

		/// <summary>Changes the fields that are sent. 200 with the new state.</summary>
		[HttpPatch("/api/org/units/{unitId:int}")]
		[ProducesResponseType(typeof(OrgUnitDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchOrgUnit([FromRoute] int unitId, [FromBody] OrgUnitPatchDto body, CancellationToken cancellationToken)
		{
			var result = await mOrgUnits.PatchAsync(CompanyId, UserId, unitId, body, cancellationToken);
			return result.Outcome == OrgOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message);
		}

		/// <summary>Deletes a unit that has no children, role assignments, assets or transfer history (the root cannot be deleted).</summary>
		[HttpDelete("/api/org/units/{unitId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeleteOrgUnit([FromRoute] int unitId, CancellationToken cancellationToken)
		{
			var outcome = await mOrgUnits.DeleteAsync(CompanyId, UserId, unitId, cancellationToken);
			return outcome == OrgOutcome.Done ? NoContent() : Failure(outcome, null);
		}

		/// <summary>
		/// Saves a draft of the tree: added, changed and removed levels, all or nothing, by the rules of create, patch and delete. Answers with the new list.
		/// A refusal names the level in its detail and carries its Id or temporary key in errors.Level.
		/// </summary>
		[HttpPost("/api/org/units/draft")]
		[ProducesResponseType(typeof(List<OrgUnitDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveOrgDraft([FromBody] OrgUnitDraftDto body, CancellationToken cancellationToken)
		{
			var result = await mOrgUnits.SaveDraftAsync(CompanyId, UserId, body, cancellationToken);
			if (result.Outcome == OrgOutcome.Done) return Ok(await mOrgUnits.ListAsync(CompanyId, UserId, cancellationToken));
			var refused = Failure(result.Outcome, result.Message);
			if (result.Level == null || refused.Value is not ProblemDetails problem) return refused;
			var text = problem.Detail;
			if (result.LevelName != null) text = $"{result.LevelName}: {text}";
			return FailFields(refused.StatusCode ?? StatusCodes.Status400BadRequest, result.Outcome == OrgOutcome.Changed ? "OrgUnitChanged" : result.Outcome.ToString(), text ?? "",
				new Dictionary<string, string[]> { ["Level"] = [result.Level] });
		}

		private ObjectResult Failure(OrgOutcome outcome, string? message)
		{
			ObjectResult Field(int status, string field, string text) =>
				FailFields(status, outcome.ToString(), message ?? text, new Dictionary<string, string[]> { [field] = [message ?? text] });
			return outcome switch
			{
				OrgOutcome.NotFound => Fail(StatusCodes.Status404NotFound, "OrgUnitNotFound", message ?? "There is no such organization unit."),
				OrgOutcome.RootExists => Fail(StatusCodes.Status409Conflict, nameof(OrgOutcome.RootExists), message ?? "The organization already has its top level."),
				OrgOutcome.RootLocked => Fail(StatusCodes.Status400BadRequest, nameof(OrgOutcome.RootLocked), message ?? "The top level cannot be moved, changed to another level, deactivated or deleted."),
				OrgOutcome.ParentRequired => Field(StatusCodes.Status400BadRequest, "ParentId", "Choose the unit this one sits under."),
				OrgOutcome.ParentNotFound => Field(StatusCodes.Status400BadRequest, "ParentId", "That parent does not exist."),
				OrgOutcome.ParentLevelTooLow => Field(StatusCodes.Status400BadRequest, "ParentId", "A unit must sit under a higher level."),
				OrgOutcome.ParentInactive => Field(StatusCodes.Status400BadRequest, "ParentId", "A unit cannot sit under an inactive unit."),
				OrgOutcome.ParentIsDescendant => Field(StatusCodes.Status400BadRequest, "ParentId", "A unit cannot move under itself or one of its own levels."),
				OrgOutcome.ChildLevelTooHigh => Field(StatusCodes.Status400BadRequest, "LevelId", "This level has children at the same or a higher level. Move them first."),
				OrgOutcome.HasChildren => Fail(StatusCodes.Status409Conflict, nameof(OrgOutcome.HasChildren), message ?? "This unit has child levels. Move or delete them first."),
				OrgOutcome.HasMembers => Fail(StatusCodes.Status409Conflict, nameof(OrgOutcome.HasMembers), message ?? "This unit has role assignments. Remove them first."),
				OrgOutcome.HasAssets => Fail(StatusCodes.Status409Conflict, nameof(OrgOutcome.HasAssets), message ?? "This unit has assets. Move them first."),
				OrgOutcome.HasStock => Fail(StatusCodes.Status409Conflict, nameof(OrgOutcome.HasStock), message ?? "This unit has stock items (archived ones count too). Move them to another branch first."),
				OrgOutcome.HasTransfers => Fail(StatusCodes.Status409Conflict, nameof(OrgOutcome.HasTransfers), message ?? "This unit is part of a transfer or loan history, so it cannot be deleted. Deactivate it instead."),
				OrgOutcome.AssetsNeedBranch => Field(StatusCodes.Status409Conflict, "LevelId", "Move its assets before changing the level."),
				OrgOutcome.HasAdminAssignments => Field(StatusCodes.Status409Conflict, "LevelId", "Remove its admin assignments before changing the level."),
				OrgOutcome.NameTaken => Field(StatusCodes.Status409Conflict, "Name", "Another unit under the same parent has that name."),
				OrgOutcome.CodeTaken => Field(StatusCodes.Status409Conflict, "Code", "Another unit in your organization has that code."),
				OrgOutcome.Changed => Fail(StatusCodes.Status409Conflict, "OrgUnitChanged", message ?? "Someone else changed this unit. Reload it and try again."),
				OrgOutcome.NotAllowed => Fail(StatusCodes.Status403Forbidden, "OrgChangeNotAllowed", message ?? "Only a System Admin of the organization can change it."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IOrgUnitsService mOrgUnits;
	}
}
