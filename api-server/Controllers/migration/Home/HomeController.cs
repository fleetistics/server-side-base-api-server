using api_server.Controllers.Base;
using api_server.Jobs;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Home
{
	/// <summary>
	/// Home: the caller's arrangement, what waits today and the suggested next steps, for any signed-in user, always of the caller's company.
	/// Errors: 400 <c>ValidationFailed</c>, 404 <c>StepNotFound</c>, 409 <c>StepChanged</c>.
	/// </summary>
	public class HomeController(IHomeLayoutService layouts, IHomeSectionsService sections, IHomeStepsService steps, IJobRequestService requests, IJobQuoteService quotes) : AuthAPIController
	{
		private const string Home = "/api/home";

		[HttpGet(Home + "/layout")]
		[ProducesResponseType(typeof(HomeLayoutDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLayout(CancellationToken cancellationToken) => Ok(await layouts.GetAsync(CompanyId, UserId, cancellationToken));

		[HttpPut(Home + "/layout")]
		[ProducesResponseType(typeof(HomeLayoutDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> SaveLayout([FromBody] HomeLayoutPutDto request, CancellationToken cancellationToken)
		{
			var errors = layouts.Check(request);
			if (errors.Count > 0) return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", errors);
			return Ok(await layouts.SaveAsync(CompanyId, UserId, request, cancellationToken));
		}

		[HttpGet(Home + "/requests")]
		[ProducesResponseType(typeof(List<JobRequestRowDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRequests(CancellationToken cancellationToken) => Ok(await requests.FirstAsync(CompanyId, HomeSectionsService.Rows, cancellationToken));

		[HttpGet(Home + "/quotes")]
		[ProducesResponseType(typeof(List<JobQuoteRowDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetQuotes(CancellationToken cancellationToken) => Ok(await quotes.FirstAsync(CompanyId, HomeSectionsService.Rows, cancellationToken));

		[HttpGet(Home + "/jobs/count")]
		[ProducesResponseType(typeof(HomeJobCountsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobCounts(CancellationToken cancellationToken) => Ok(await sections.JobCountsAsync(CompanyId, cancellationToken));

		[HttpGet(Home + "/jobs")]
		[ProducesResponseType(typeof(List<HomeJobDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobs(CancellationToken cancellationToken) => Ok(await sections.JobsAsync(CompanyId, cancellationToken));

		[HttpGet(Home + "/appointments/count")]
		[ProducesResponseType(typeof(HomeAppointmentCountsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetAppointmentCounts(CancellationToken cancellationToken) => Ok(await sections.AppointmentCountsAsync(CompanyId, cancellationToken));

		[HttpGet(Home + "/activities/count")]
		[ProducesResponseType(typeof(HomeActivityCountsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetActivityCounts(CancellationToken cancellationToken) => Ok(await sections.ActivityCountsAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Home + "/activities")]
		[ProducesResponseType(typeof(List<HomeActivityDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetActivities(CancellationToken cancellationToken) => Ok(await sections.ActivitiesAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Home + "/steps/count")]
		[ProducesResponseType(typeof(HomeStepCountsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStepCounts([FromQuery] string[] kinds, CancellationToken cancellationToken) =>
			Ok(await steps.CountAsync(CompanyId, UserId, kinds, cancellationToken));

		[HttpGet(Home + "/steps")]
		[ProducesResponseType(typeof(HomeStepPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSteps([FromQuery] string[] kinds, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await steps.ListAsync(CompanyId, UserId, kinds, page, cancellationToken));

		[HttpPut(Home + "/steps/{kind}/{recordId:int}/dismiss")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> DismissStep([FromRoute] string kind, [FromRoute] int recordId, [FromBody] HomeStepStateDto state, CancellationToken cancellationToken) =>
			await steps.DismissAsync(CompanyId, UserId, kind, recordId, state, cancellationToken) switch
			{
				HomeDismissOutcome.NotFound => Fail(StatusCodes.Status404NotFound, "StepNotFound", "This step does not exist."),
				HomeDismissOutcome.Changed => Fail(StatusCodes.Status409Conflict, "StepChanged", "The record changed. Look at the list again."),
				_ => NoContent(),
			};

		[HttpDelete(Home + "/steps/dismissed")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		public async Task<IActionResult> RestoreSteps([FromQuery] string[] kinds, CancellationToken cancellationToken)
		{
			await steps.RestoreAsync(CompanyId, UserId, kinds, cancellationToken);
			return NoContent();
		}
	}
}
