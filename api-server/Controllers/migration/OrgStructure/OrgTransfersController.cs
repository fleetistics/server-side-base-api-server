using api_server.Controllers.Base;
using api_server.OrgAssets;
using Microsoft.AspNetCore.Mvc;

namespace api_server.OrgStructure
{
	/// <summary>
	/// Transfers and loans of the caller's company (Organization > Transfers & Loans). Thin: the rules live in <see cref="IOrgTransfersService"/> (mixed area OrgAssets, because a write
	/// touches units, assignments and assets together). Any member of the company may read and write; every query is scoped to the CompanyId of the token, and who sees the page is
	/// decided by the menu rights.
	/// Errors: 404 <c>TransferNotFound</c>; 400 <c>ValidationFailed</c> (also errors.Until: the return date must be later than today in the company's time zone), <c>AssetNotFound</c>,
	/// <c>AssetSold</c>, <c>AssetHasNoBranch</c> (errors.AssetId), <c>UserNotMember</c>, <c>UserHasNoMainUnit</c> (errors.UserId), <c>OrgUnitNotFound</c>, <c>OrgUnitNotBranch</c>,
	/// <c>OrgUnitInactive</c>, <c>SameBranch</c>, <c>RoleLevelMismatch</c> (errors.ToOrgUnitId); 409 <c>AssetOnLoan</c> (errors.AssetId), <c>AssignmentExists</c> (errors.UserId),
	/// <c>LoanNotActive</c>, <c>OrgTransferChanged</c>.
	/// </summary>
	public class OrgTransfersController : AuthAPIController
	{
		public OrgTransfersController(IOrgTransfersService transfers)
		{
			mTransfers = transfers;
		}

		/// <summary>The company's transfers and loans, newest first. <c>IsOverdue</c> is computed on read (an active loan past its return-by date in the company's time zone).</summary>
		[HttpGet("/api/org/transfers")]
		[ProducesResponseType(typeof(List<OrgTransferDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOrgTransfers(CancellationToken cancellationToken)
		{
			return Ok(await mTransfers.ListAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>
		/// Transfers an asset (its branch becomes the target), lends an asset (it stays on its home branch until the loan is returned), or transfers a user (the user's main row moves).
		/// A repeated request (the shared retry of 5xx) answers 400 SameBranch or 409 AssetOnLoan; the list refresh then shows the row.
		/// </summary>
		[HttpPost("/api/org/transfers")]
		[ProducesResponseType(typeof(OrgTransferDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateOrgTransfer([FromBody] OrgTransferCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mTransfers.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == TransferOutcome.Done ? Created($"/api/org/transfers/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Message);
		}

		/// <summary>Closes an active loan once. 200 with the updated row. The asset is not written: it never left its home branch.</summary>
		[HttpPost("/api/org/transfers/{transferId:int}/return")]
		[ProducesResponseType(typeof(OrgTransferDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReturnOrgTransfer([FromRoute] int transferId, CancellationToken cancellationToken)
		{
			var result = await mTransfers.ReturnAsync(CompanyId, UserId, transferId, cancellationToken);
			return result.Outcome == TransferOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message);
		}

		private ObjectResult Failure(TransferOutcome outcome, string? message)
		{
			ObjectResult Field(int status, string code, string field, string text) =>
				FailFields(status, code, message ?? text, new Dictionary<string, string[]> { [field] = [message ?? text] });
			return outcome switch
			{
				TransferOutcome.NotFound => Fail(StatusCodes.Status404NotFound, "TransferNotFound", message ?? "There is no such transfer or loan."),
				TransferOutcome.AssetNotFound => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.AssetNotFound), "AssetId", "That asset does not exist."),
				TransferOutcome.AssetSold => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.AssetSold), "AssetId", "A sold asset cannot be transferred or lent."),
				TransferOutcome.AssetHasNoBranch => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.AssetHasNoBranch), "AssetId", "This asset has no branch, so it cannot be lent. Set its branch first."),
				TransferOutcome.UserNotMember => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.UserNotMember), "UserId", "That user is not an active member of your company."),
				TransferOutcome.UserHasNoMainUnit => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.UserHasNoMainUnit), "UserId", "This user has no main unit. Give them a role first."),
				TransferOutcome.OrgUnitNotFound => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.OrgUnitNotFound), "ToOrgUnitId", "That branch does not exist."),
				TransferOutcome.OrgUnitNotBranch => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.OrgUnitNotBranch), "ToOrgUnitId", "Choose a branch, not a division or region."),
				TransferOutcome.OrgUnitInactive => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.OrgUnitInactive), "ToOrgUnitId", "That branch is inactive."),
				TransferOutcome.SameBranch => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.SameBranch), "ToOrgUnitId", "Choose a branch other than the current one."),
				TransferOutcome.RoleLevelMismatch => Field(StatusCodes.Status400BadRequest, nameof(TransferOutcome.RoleLevelMismatch), "ToOrgUnitId", "This user's main role is an admin role above branch level, which cannot move to a branch."),
				TransferOutcome.InvalidUntil => Field(StatusCodes.Status400BadRequest, "ValidationFailed", "Until", "The return date must be later than today."),
				TransferOutcome.AssetOnLoan => Field(StatusCodes.Status409Conflict, nameof(TransferOutcome.AssetOnLoan), "AssetId", "This asset is on loan. Return it first."),
				TransferOutcome.AssignmentExists => Field(StatusCodes.Status409Conflict, nameof(TransferOutcome.AssignmentExists), "UserId", "That user already has this role at that branch."),
				TransferOutcome.LoanNotActive => Fail(StatusCodes.Status409Conflict, nameof(TransferOutcome.LoanNotActive), message ?? "This is not an active loan."),
				TransferOutcome.Changed => Fail(StatusCodes.Status409Conflict, "OrgTransferChanged", message ?? "The data changed while you were saving. Reload and try again."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IOrgTransfersService mTransfers;
	}
}
