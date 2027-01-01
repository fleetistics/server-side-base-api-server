using Microsoft.AspNetCore.Mvc;

namespace api_server.Jobs
{
	/// <summary>
	/// One job of the company of the session; any signed-in user. Errors: 400 <c>ValidationFailed</c>; 404 <c>JobNotFound</c>; 409 <c>JobChanged</c>,
	/// <c>JobStep</c>.
	/// </summary>
	public class JobsController(IJobService jobs) : JobsAreaController
	{
		private const string Route = "/api/jobs/{id:int}";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(JobDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetJob([FromRoute] int id, CancellationToken cancellationToken) => Respond(await jobs.GetAsync(CompanyId, UserId, id, cancellationToken));

		[HttpPut(Route)]
		[ProducesResponseType(typeof(JobDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateJob([FromRoute] int id, [FromBody] UpdateJobDto body, CancellationToken cancellationToken) =>
			Respond(await jobs.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		/// <summary>Puts an asset on the job. Refused for a sold asset and one in the shop or out of service.</summary>
		[HttpPut(Route + "/asset")]
		[ProducesResponseType(typeof(JobDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetJobAsset([FromRoute] int id, [FromBody] SetJobAssetDto body, CancellationToken cancellationToken) =>
			Respond(await jobs.SetAssetAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/step")]
		[ProducesResponseType(typeof(JobDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> MoveJob([FromRoute] int id, [FromBody] MoveJobDto body, CancellationToken cancellationToken) =>
			Respond(await jobs.MoveAsync(CompanyId, UserId, id, body, cancellationToken));
	}
}
