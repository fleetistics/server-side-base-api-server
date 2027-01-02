using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Groups: the asset groups of the caller's company and which asset is in which. Any member of the company may read and write; every query is scoped to the CompanyId of the
	/// token. Errors: 400 <c>ValidationFailed</c> (Name, Description, Color), 404 <c>FleetGroupNotFound</c> / <c>AssetNotFound</c>, 409 <c>FleetGroupChanged</c>.
	/// </summary>
	public class FleetGroupsController : AuthAPIController
	{
		public FleetGroupsController(IFleetGroupsService groups)
		{
			mGroups = groups;
		}

		/// <summary>The company's groups by id, each with the ids of its assets.</summary>
		[HttpGet("/api/fleet/groups")]
		[ProducesResponseType(typeof(List<FleetGroupDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetGroups(CancellationToken cancellationToken)
		{
			return Ok(await mGroups.ListAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>Adds a group. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/fleet/groups")]
		[Idempotent]
		[ProducesResponseType(typeof(FleetGroupDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateGroup([FromBody] FleetGroupCreateDto body, CancellationToken cancellationToken)
		{
			var group = await mGroups.CreateAsync(CompanyId, body, cancellationToken);
			return Created($"/api/fleet/groups/{group.Id}", group);
		}

		/// <summary>Changes the fields that are sent.</summary>
		[HttpPatch("/api/fleet/groups/{groupId:int}")]
		[ProducesResponseType(typeof(FleetGroupDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchGroup([FromRoute] int groupId, [FromBody] FleetGroupPatchDto body, CancellationToken cancellationToken)
		{
			var result = await mGroups.PatchAsync(CompanyId, UserId, groupId, body, cancellationToken);
			return result.Outcome == FleetGroupOutcome.Done ? Ok(result.Value) : Failure(result.Outcome);
		}

		/// <summary>Deletes a group; its assets become unassigned. A repeated delete answers 404.</summary>
		[HttpDelete("/api/fleet/groups/{groupId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteGroup([FromRoute] int groupId, CancellationToken cancellationToken)
		{
			return Answer(await mGroups.DeleteAsync(CompanyId, UserId, groupId, cancellationToken));
		}

		/// <summary>Puts the asset in the group, out of any other. 204 also when it is already there.</summary>
		[HttpPut("/api/fleet/groups/{groupId:int}/assets/{assetId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> AssignAsset([FromRoute] int groupId, [FromRoute] int assetId, CancellationToken cancellationToken)
		{
			return Answer(await mGroups.AssignAsync(CompanyId, UserId, groupId, assetId, cancellationToken));
		}

		/// <summary>Takes the asset out of its group. 204 also when it is in none.</summary>
		[HttpDelete("/api/fleet/groups/assets/{assetId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> UnassignAsset([FromRoute] int assetId, CancellationToken cancellationToken)
		{
			return Answer(await mGroups.UnassignAsync(CompanyId, UserId, assetId, cancellationToken));
		}

		private IActionResult Answer(FleetGroupOutcome outcome) => outcome == FleetGroupOutcome.Done ? NoContent() : Failure(outcome);

		private ObjectResult Failure(FleetGroupOutcome outcome) => outcome switch
		{
			FleetGroupOutcome.FleetGroupNotFound => Fail(StatusCodes.Status404NotFound, nameof(FleetGroupOutcome.FleetGroupNotFound), "There is no such group."),
			FleetGroupOutcome.AssetNotFound => Fail(StatusCodes.Status404NotFound, nameof(FleetGroupOutcome.AssetNotFound), "There is no such asset."),
			FleetGroupOutcome.FleetGroupChanged => Fail(StatusCodes.Status409Conflict, nameof(FleetGroupOutcome.FleetGroupChanged), "Someone else changed this group. Reload it and try again."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IFleetGroupsService mGroups;
	}
}
