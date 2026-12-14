using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.MapIcons
{
	/// <summary>
	/// The history of icon changes (companyMapIcons_spec.md section 6.6). The portal owner sees every entry; an Active user of a company sees
	/// only the entries of their own company. The company always comes from the access token.
	/// </summary>
	public class MapIconChangeLogController : AuthAPIController
	{
		public MapIconChangeLogController(IMapIconChangeLogService changeLog)
		{
			mChangeLog = changeLog;
		}

		/// <summary>A page of the change log, newest first. <c>take</c> is 1 to 200 (default 50); <c>iconId</c> keeps only the entries about that icon.</summary>
		[HttpGet("/api/map-icons/change-log")]
		[ProducesResponseType(typeof(MapIconChangeLogPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetChangeLog([FromQuery] int skip = 0, [FromQuery] int take = 50, [FromQuery] int? iconId = null, CancellationToken cancellationToken = default)
		{
			var result = await mChangeLog.ListAsync(UserId, CompanyId, skip, take, iconId, cancellationToken);
			return result.Outcome switch
			{
				MapIconOutcome.Done => Ok(result.Value),
				MapIconOutcome.NotAllowed => Fail(StatusCodes.Status403Forbidden, nameof(MapIconOutcome.NotAllowed), "You are not an active member of this company."),
				MapIconOutcome.Invalid when result.Errors != null => FailFields(StatusCodes.Status400BadRequest, nameof(MapIconOutcome.Invalid), "The request is not valid.", result.Errors),
				_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
			};
		}

		private readonly IMapIconChangeLogService mChangeLog;
	}
}
