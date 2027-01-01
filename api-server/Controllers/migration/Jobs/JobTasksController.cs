using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Jobs
{
	/// <summary>
	/// The tasks of the jobs of the company of the session; any signed-in user. A missing, foreign or deleted task does not exist here.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>TaskNotFound</c>, <c>JobNotFound</c>; 409 <c>TaskChanged</c>.
	/// </summary>
	public class JobTasksController(IJobTaskService tasks) : JobsAreaController
	{
		private const string Route = "/api/jobs/tasks";

		/// <summary><c>filter</c>: all, open, inprogress, done or overdue.</summary>
		[HttpGet(Route)]
		[ProducesResponseType(typeof(JobTaskPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobTasks([FromQuery] string? filter, [FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await tasks.ListAsync(CompanyId, filter, search, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet(Route + "/summary")]
		[ProducesResponseType(typeof(JobTaskSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobTaskSummary(CancellationToken cancellationToken) => Ok(await tasks.SummaryAsync(CompanyId, cancellationToken));

		[HttpGet("/api/jobs/{id:int}/tasks")]
		[ProducesResponseType(typeof(List<JobTaskDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetTasksOfJob([FromRoute] int id, CancellationToken cancellationToken) => Respond(await tasks.OfJobAsync(CompanyId, id, cancellationToken));

		/// <summary>The jobs that can get a task.</summary>
		[HttpGet("/api/jobs/open")]
		[ProducesResponseType(typeof(OpenJobListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOpenJobs([FromQuery] string? search, CancellationToken cancellationToken) => Ok(await tasks.OpenJobsAsync(CompanyId, search, cancellationToken));

		/// <summary>The open jobs of one asset, newest first: the first ten and how many there are.</summary>
		[HttpGet("/api/jobs/by-asset/{assetId:int}")]
		[ProducesResponseType(typeof(AssetJobListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOpenJobsOfAsset([FromRoute] int assetId, CancellationToken cancellationToken) => Ok(await tasks.OpenJobsOfAssetAsync(CompanyId, assetId, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost(Route)]
		[ProducesResponseType(typeof(JobTaskDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateJobTask([FromBody] SaveJobTaskDto body, CancellationToken cancellationToken) =>
			Respond(await tasks.CreateAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPut(Route + "/{id:int}")]
		[ProducesResponseType(typeof(JobTaskDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateJobTask([FromRoute] int id, [FromBody] UpdateJobTaskDto body, CancellationToken cancellationToken) =>
			Respond(await tasks.UpdateAsync(CompanyId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/status")]
		[ProducesResponseType(typeof(JobTaskDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SetJobTaskStatus([FromRoute] int id, [FromBody] JobTaskStatusDto body, CancellationToken cancellationToken) =>
			Respond(await tasks.SetStatusAsync(CompanyId, UserId, id, body, cancellationToken));

		/// <summary>Hides the task; answers with it as it was.</summary>
		[HttpPost(Route + "/{id:int}/delete")]
		[ProducesResponseType(typeof(JobTaskDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeleteJobTask([FromRoute] int id, [FromBody] JobTaskVersionDto body, CancellationToken cancellationToken) =>
			Respond(await tasks.DeleteAsync(CompanyId, id, body.Version, cancellationToken));
	}
}
