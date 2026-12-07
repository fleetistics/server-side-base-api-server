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
		/// 204 when nothing changed; 410 when the company is closed or inactive.
		/// POST only because the request is a body; the call changes nothing.
		/// </summary>
		[HttpPost("/api/mission/context")]
		[ProducesResponseType(typeof(MissionContextDelta), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetContextDelta([FromBody] MissionContextDeltaRequest request, CancellationToken cancellationToken)
		{
			MissionContextDeltaResult result;
			try
			{
				result = await mMissionContext.GetContextDeltaAsync(UserId, CompanyId, request, cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The client went away (timeout, app closed, a newer poll); nobody reads this response.
				return StatusCode(StatusCodes.Status499ClientClosedRequest);
			}
			return result.Outcome switch
			{
				MissionContextDeltaOutcome.CompanyUnavailable => Fail(StatusCodes.Status410Gone, "MissionGone", "The mission has ended or you are no longer in it."),
				MissionContextDeltaOutcome.NoChanges => NoContent(),
				_ => Ok(result.Delta)
			};
		}

		private readonly IMissionContextService mMissionContext;
	}
}
