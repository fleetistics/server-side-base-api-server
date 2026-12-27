using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Jobs
{
	/// <summary>
	/// The requests for work of the company of the session; any signed-in user. What belongs to another company or was deleted does not exist.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>RequestNotFound</c>; 409 <c>RequestChanged</c>, <c>RequestConverted</c>, <c>RequestArchived</c>, <c>RequestStatus</c>.
	/// </summary>
	public class JobRequestsController(IJobRequestService requests, IJobPeopleService people) : JobsAreaController
	{
		private const string Route = "/api/jobs/requests";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(JobRequestPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobRequests([FromQuery] string? status, [FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await requests.ListAsync(CompanyId, status, search, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet(Route + "/summary")]
		[ProducesResponseType(typeof(JobRequestSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobRequestSummary(CancellationToken cancellationToken) => Ok(await requests.SummaryAsync(CompanyId, cancellationToken));

		[HttpGet(Route + "/{id:int}")]
		[ProducesResponseType(typeof(JobRequestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetJobRequest([FromRoute] int id, CancellationToken cancellationToken) => Respond(await requests.GetAsync(CompanyId, UserId, id, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost(Route)]
		[ProducesResponseType(typeof(CreatedJobRecordDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateJobRequest([FromBody] SaveJobRequestDto body, CancellationToken cancellationToken) =>
			Respond(await requests.CreateAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPut(Route + "/{id:int}")]
		[ProducesResponseType(typeof(JobRequestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateJobRequest([FromRoute] int id, [FromBody] UpdateJobRequestDto body, CancellationToken cancellationToken) =>
			Respond(await requests.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/assessment")]
		[ProducesResponseType(typeof(JobRequestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ScheduleJobAssessment([FromRoute] int id, [FromBody] ScheduleAssessmentDto body, CancellationToken cancellationToken) =>
			Respond(await requests.ScheduleAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/assessment-done")]
		[ProducesResponseType(typeof(JobRequestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CompleteJobAssessment([FromRoute] int id, [FromBody] AssessmentDoneDto body, CancellationToken cancellationToken) =>
			Respond(await requests.AssessedAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpPost(Route + "/{id:int}/archive")]
		[ProducesResponseType(typeof(JobRequestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ArchiveJobRequest([FromRoute] int id, [FromBody] JobRequestStepDto body, CancellationToken cancellationToken) =>
			Respond(await requests.ArchiveAsync(CompanyId, UserId, id, body.Version, true, cancellationToken));

		[HttpPost(Route + "/{id:int}/unarchive")]
		[ProducesResponseType(typeof(JobRequestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UnarchiveJobRequest([FromRoute] int id, [FromBody] JobRequestStepDto body, CancellationToken cancellationToken) =>
			Respond(await requests.ArchiveAsync(CompanyId, UserId, id, body.Version, false, cancellationToken));

		[HttpPost(Route + "/{id:int}/delete")]
		[ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DeleteJobRequest([FromRoute] int id, [FromBody] JobRequestStepDto body, CancellationToken cancellationToken) =>
			Respond(await requests.DeleteAsync(CompanyId, UserId, id, body.Version, cancellationToken));

		/// <summary>409 <c>RequestConverted</c> carries the job as <c>JobId</c>.</summary>
		[HttpPost(Route + "/{id:int}/convert")]
		[ProducesResponseType(typeof(CreatedJobRecordDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ConvertJobRequest([FromRoute] int id, [FromBody] ConvertJobRequestDto body, CancellationToken cancellationToken)
		{
			var result = await requests.ConvertAsync(CompanyId, UserId, id, body, cancellationToken);
			var answer = Respond(result);
			if (result is { Outcome: JobOutcome.RequestConverted, Value: { } job } && answer is ObjectResult { Value: ProblemDetails problem }) problem.Extensions["JobId"] = job.Id;
			return answer;
		}

		[HttpGet("/api/jobs/contacts")]
		[ProducesResponseType(typeof(List<JobContactDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobContacts([FromQuery] string? search, [FromQuery] short? kind, CancellationToken cancellationToken) =>
			Ok(await people.ContactsAsync(CompanyId, UserId, search, kind, cancellationToken));

		[HttpGet("/api/jobs/contacts/{userId:int}/sites")]
		[ProducesResponseType(typeof(List<JobSiteDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobContactSites([FromRoute] int userId, CancellationToken cancellationToken) =>
			Ok(await requests.SitesAsync(CompanyId, UserId, userId, cancellationToken));

		[HttpGet("/api/jobs/people")]
		[ProducesResponseType(typeof(List<JobPersonDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobPeople(CancellationToken cancellationToken) => Ok(await people.PeopleAsync(CompanyId, cancellationToken));
	}
}
