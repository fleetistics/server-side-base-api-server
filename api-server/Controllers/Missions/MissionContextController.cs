using api_server.Controllers.Base;

using Microsoft.AspNetCore.Mvc;

namespace api_server.Missions
{
	/// <summary>Mission context sync for the current user's company (see missionContextService_final.md).</summary>
	public class MissionContextController : AuthAPIController
	{
		public MissionContextController(IMissionContextService missionContext)
		{
			mMissionContext = missionContext;
		}

		/// <summary>
		/// Changes to the mission context of the current user's company since <c>DbLastUpdate</c> in the body (unix ms,
		/// the DbLastUpdate of the previous response), or a full snapshot (DoReloadAll) when it is missing or too old.
		/// 204 when nothing changed; 410 when the user has no company or it is closed or inactive.
		/// POST only because the request is a body; the call changes nothing.
		/// </summary>
		[HttpPost("/api/mission/context")]
		[ProducesResponseType(typeof(MissionContextDelta), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetContextDelta([FromBody] MissionContextDeltaRequest request, CancellationToken cancellationToken)
		{
			if (CompanyId == null) return StatusCode(StatusCodes.Status410Gone);
			MissionContextDeltaResult result;
			try
			{
				result = await mMissionContext.GetContextDeltaAsync(UserId, CompanyId.Value, request, cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The client went away (timeout, app closed, a newer poll); nobody reads this response.
				return StatusCode(StatusCodes.Status499ClientClosedRequest);
			}
			return result.Outcome switch
			{
				MissionContextDeltaOutcome.CompanyUnavailable => StatusCode(StatusCodes.Status410Gone),
				MissionContextDeltaOutcome.NoChanges => NoContent(),
				_ => Ok(result.Delta)
			};
		}

		private readonly IMissionContextService mMissionContext;
	}
}
