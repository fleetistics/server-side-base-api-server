using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Roadside
{
	/// <summary>Roadside &gt; Event Log: every roadside event of the token's company, for any signed-in user. 400 ValidationFailed for a bad filter.</summary>
	public class RoadsideLogController(IRoadsideLogService log) : AuthAPIController
	{
		private const string Route = "/api/roadside/events/log";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(RoadsideLogDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetRoadsideLog([FromQuery] RoadsideLogQuery query, CancellationToken cancellationToken) =>
			Ok(await log.ListAsync(CompanyId, UserId, query, cancellationToken));

		[HttpGet(Route + "/export")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "text/csv")]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> ExportRoadsideLog([FromQuery] RoadsideLogFilter filter, CancellationToken cancellationToken) =>
			File(await log.ExportAsync(CompanyId, UserId, filter, cancellationToken), "text/csv; charset=utf-8", "roadside-log.csv");
	}
}
