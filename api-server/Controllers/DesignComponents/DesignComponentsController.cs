using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.DesignComponents
{
	/// <summary>
	/// The Portal Admin design components screen: every route of the imported designs, its design component and the portal pages it
	/// was migrated to, the editor of those page links, and the editor of a route's area, migration stage and statuses.
	///
	/// Saving needs a caller whose company has level SiteOwner; every other caller gets 403 <c>SiteOwnerOnly</c>.
	/// Errors: 400 <c>ValidationFailed</c> (PageIds, ExpectedPageIds), 400 <c>PageNotFound</c>, 403 <c>SiteOwnerOnly</c>,
	/// 404 <c>DesignRouteNotFound</c>, 409 <c>DesignRoutePagesChanged</c>, 409 <c>DesignComponentNotFound</c>.
	/// The route editor also answers 400 <c>ValidationFailed</c> (its values), 400 <c>DesignAreaNotFound</c> and 409
	/// <c>DesignRouteChanged</c>.
	///
	/// NOTE: reading is not restricted by role yet (see RolesAdminController).
	/// </summary>
	public class DesignComponentsController : AuthAPIController
	{
		public DesignComponentsController(IDesignComponentsService designComponents)
		{
			mDesignComponents = designComponents;
		}

		/// <summary>The design routes by route key with the migration totals; of one design when aiDesignId is given.</summary>
		[HttpGet("/api/admin/design-components")]
		[ProducesResponseType(typeof(DesignComponentsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> List([FromQuery] int? aiDesignId, CancellationToken cancellationToken) =>
			Ok(await mDesignComponents.ListAsync(aiDesignId, cancellationToken));

		/// <summary>Replaces the portal pages a design route is linked to. ExpectedPageIds is the set the editor started from.</summary>
		[HttpPut("/api/admin/design-components/routes/{routeId:int}/pages")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetRoutePages([FromRoute] int routeId, [FromBody] DesignRoutePagesPutDto body, CancellationToken cancellationToken)
		{
			var outcome = await mDesignComponents.SetRoutePagesAsync(CompanyId, routeId, body, cancellationToken);
			return outcome == DesignRoutePagesOutcome.Done ? NoContent() : Failure(outcome);
		}

		/// <summary>Saves the area, migration stage and status of a route and the status of its component.</summary>
		[HttpPut("/api/admin/design-components/routes/{routeId:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateRoute([FromRoute] int routeId, [FromBody] DesignRoutePutDto body, CancellationToken cancellationToken)
		{
			var outcome = await mDesignComponents.UpdateRouteAsync(CompanyId, routeId, body, cancellationToken);
			return outcome == DesignRouteOutcome.Done ? NoContent() : Failure(outcome);
		}

		private ObjectResult Failure(DesignRouteOutcome outcome) => outcome switch
		{
			DesignRouteOutcome.SiteOwnerOnly => Fail(StatusCodes.Status403Forbidden, nameof(DesignRouteOutcome.SiteOwnerOnly), "Only the operator can edit design routes."),
			DesignRouteOutcome.DesignRouteNotFound => Fail(StatusCodes.Status404NotFound, nameof(DesignRouteOutcome.DesignRouteNotFound), "That design route no longer exists."),
			DesignRouteOutcome.DesignRouteChanged => Fail(StatusCodes.Status409Conflict, nameof(DesignRouteOutcome.DesignRouteChanged), "Someone else changed this route or its component. Close this window and open it again."),
			DesignRouteOutcome.DesignComponentNotFound => Fail(StatusCodes.Status409Conflict, nameof(DesignRouteOutcome.DesignComponentNotFound), "This route has no design component, so there is no component status to set."),
			DesignRouteOutcome.DesignAreaNotFound => FailFields(StatusCodes.Status400BadRequest, nameof(DesignRouteOutcome.DesignAreaNotFound), "That area no longer exists.",
				new Dictionary<string, string[]> { [nameof(DesignRoutePutDto.AiDesignAreaId)] = ["That area no longer exists."] }),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private ObjectResult Failure(DesignRoutePagesOutcome outcome) => outcome switch
		{
			DesignRoutePagesOutcome.SiteOwnerOnly => Fail(StatusCodes.Status403Forbidden, nameof(DesignRoutePagesOutcome.SiteOwnerOnly), "Only the operator can edit linked pages."),
			DesignRoutePagesOutcome.DesignRouteNotFound => Fail(StatusCodes.Status404NotFound, nameof(DesignRoutePagesOutcome.DesignRouteNotFound), "That design route no longer exists."),
			DesignRoutePagesOutcome.DesignRoutePagesChanged => Fail(StatusCodes.Status409Conflict, nameof(DesignRoutePagesOutcome.DesignRoutePagesChanged), "Someone else changed these links. Close this window and open it again."),
			DesignRoutePagesOutcome.PageNotFound => FailFields(StatusCodes.Status400BadRequest, nameof(DesignRoutePagesOutcome.PageNotFound), "One of the added pages is not a portal page.",
				new Dictionary<string, string[]> { [nameof(DesignRoutePagesPutDto.PageIds)] = ["One of the added pages is not a portal page."] }),
			DesignRoutePagesOutcome.DesignComponentNotFound => Fail(StatusCodes.Status409Conflict, nameof(DesignRoutePagesOutcome.DesignComponentNotFound), "This route has no design component, so no page can be linked to it."),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IDesignComponentsService mDesignComponents;
	}
}
