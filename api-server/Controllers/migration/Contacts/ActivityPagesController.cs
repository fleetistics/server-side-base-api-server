using api_server.Controllers.Base;
using api_server.Controllers.Contacts.Services;
using api_server.Controllers.migration.Contacts.Dto;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Controllers.migration.Contacts
{
	/// <summary>The reads of the Activities page, beside <c>GET /api/contacts/activities</c>, with the same visibility and no new access rule.</summary>
	public class ActivityPagesController : AuthAPIController
	{
		public ActivityPagesController(IActivityPagesService activities)
		{
			mActivities = activities;
		}

		[HttpGet("/api/contacts/activities/page")]
		[ProducesResponseType(typeof(ActivityPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetPage([FromQuery] ActivityPageQuery query, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Answer(await mActivities.PageAsync(companyId, UserId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/activities/summary")]
		[ProducesResponseType(typeof(ActivitySummaryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetSummary([FromQuery] ActivitySummaryQuery query, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Ok(await mActivities.SummaryAsync(companyId, UserId, query, cancellationToken));
		}

		[HttpGet("/api/contacts/activities/filter-options")]
		[ProducesResponseType(typeof(ActivityFilterOptionsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetFilterOptions(CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Ok(await mActivities.FilterOptionsAsync(companyId, UserId, cancellationToken));
		}

		[HttpGet("/api/contacts/activities/export")]
		[ProducesResponseType(typeof(ActivityExportDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetExport([FromQuery] ActivitySortQuery query, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			return Answer(await mActivities.ExportAsync(companyId, UserId, query, cancellationToken));
		}

		private IActionResult Answer<T>(ContactResult<T> result) =>
			result.Outcome == ContactOutcome.Done ? Ok(result.Value) : Problem(title: "Invalid input", detail: result.Message, statusCode: StatusCodes.Status400BadRequest);

		private readonly IActivityPagesService mActivities;
	}
}
