using api_server.Controllers.Base;
using api_server.Controllers.Join;
using api_server.FleetManagement;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace api_server.ScheduledReports
{
	/// <summary>
	/// The scheduled reports of the company of the session, for any signed-in user of it. What belongs to another company does not exist. Errors: 400
	/// <c>ValidationFailed</c>; 404 <c>ScheduleNotFound</c>, <c>RunNotFound</c>, <c>FileMissing</c>; 409 <c>ScheduleChanged</c>, <c>TooManySchedules</c>,
	/// <c>PortalAddressMissing</c>; 503 <c>FileStorageUnavailable</c>.
	/// </summary>
	public class ScheduledReportsController : AuthAPIController
	{
		public ScheduledReportsController(IScheduledReportsService reports, IIncidentFileStore files, IOptions<JoinOptions> portal, IConfiguration configuration)
		{
			mReports = reports;
			mFiles = files;
			mPortal = portal.Value;
			mConfiguration = configuration;
		}

		[HttpGet("/api/scheduled-reports/options")]
		[ProducesResponseType(typeof(ScheduledReportOptionsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetScheduledReportOptions(CancellationToken cancellationToken) => Ok(await mReports.OptionsAsync(CompanyId, cancellationToken));

		/// <summary>Twenty active members of the company, by name.</summary>
		[HttpGet("/api/scheduled-reports/members")]
		[ProducesResponseType(typeof(List<ReportMemberDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetScheduledReportMembers([FromQuery] string? search, CancellationToken cancellationToken) =>
			Ok(await mReports.MembersAsync(CompanyId, UserId, search, cancellationToken));

		[HttpGet("/api/scheduled-reports/summary")]
		[ProducesResponseType(typeof(ScheduledReportSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetScheduledReportSummary(CancellationToken cancellationToken) => Ok(await mReports.SummaryAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/scheduled-reports")]
		[ProducesResponseType(typeof(ReportSchedulePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetReportSchedules([FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default,
			[FromQuery] string? show = null)
		{
			if (show is not (null or "active" or "due"))
				return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", new Dictionary<string, string[]> { ["Show"] = ["There is no such filter."] });
			return Ok(await mReports.ListAsync(CompanyId, UserId, search, show, Math.Clamp(page, 1, 10_000), cancellationToken));
		}

		[HttpGet("/api/scheduled-reports/{id:int}")]
		[ProducesResponseType(typeof(ReportScheduleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetReportSchedule([FromRoute] int id, CancellationToken cancellationToken) =>
			await mReports.ReadAsync(CompanyId, UserId, id, cancellationToken) is { } schedule ? Ok(schedule) : Failure(new(ScheduledReportOutcome.ScheduleNotFound));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/scheduled-reports")]
		[ProducesResponseType(typeof(ReportScheduleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateReportSchedule([FromBody] ReportScheduleSaveDto body, CancellationToken cancellationToken) =>
			await AnswerAsync(await mReports.CreateAsync(CompanyId, UserId, body, PortalUrl(), cancellationToken), cancellationToken);

		[HttpPut("/api/scheduled-reports/{id:int}")]
		[ProducesResponseType(typeof(ReportScheduleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateReportSchedule([FromRoute] int id, [FromBody] ReportScheduleSaveDto body, CancellationToken cancellationToken) =>
			await AnswerAsync(await mReports.UpdateAsync(CompanyId, UserId, id, body, PortalUrl(), cancellationToken), cancellationToken);

		[HttpPost("/api/scheduled-reports/{id:int}/pause")]
		[ProducesResponseType(typeof(ReportScheduleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> PauseReportSchedule([FromRoute] int id, CancellationToken cancellationToken) =>
			await AnswerAsync(await mReports.PauseAsync(CompanyId, UserId, id, cancellationToken), cancellationToken);

		[HttpPost("/api/scheduled-reports/{id:int}/resume")]
		[ProducesResponseType(typeof(ReportScheduleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> ResumeReportSchedule([FromRoute] int id, [FromBody] ReportScheduleResumeDto body, CancellationToken cancellationToken) =>
			await AnswerAsync(await mReports.ResumeAsync(CompanyId, UserId, id, body, cancellationToken), cancellationToken);

		[HttpDelete("/api/scheduled-reports/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteReportSchedule([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mReports.DeleteAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == ScheduledReportOutcome.Done ? NoContent() : Failure(result);
		}

		/// <summary>A run of the saved schedule now; the next run does not move. Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/scheduled-reports/{id:int}/send-now")]
		[ProducesResponseType(typeof(ReportRunDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> SendReportNow([FromRoute] int id, CancellationToken cancellationToken)
		{
			var result = await mReports.SendNowAsync(CompanyId, UserId, id, cancellationToken);
			return result.Outcome == ScheduledReportOutcome.Done ? Ok(await mReports.RunAsync(CompanyId, UserId, result.Id, cancellationToken)) : Failure(result);
		}

		/// <summary>Twenty runs, the newest first, of one schedule or of all.</summary>
		[HttpGet("/api/scheduled-reports/runs")]
		[ProducesResponseType(typeof(ReportRunPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetReportRuns([FromQuery] int? scheduleId, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await mReports.RunsAsync(CompanyId, UserId, scheduleId, Math.Clamp(page, 1, 100_000), cancellationToken));

		[HttpGet("/api/scheduled-reports/runs/{runId:int}")]
		[ProducesResponseType(typeof(ReportRunDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetReportRun([FromRoute] int runId, CancellationToken cancellationToken) =>
			await mReports.RunAsync(CompanyId, UserId, runId, cancellationToken) is { } run ? Ok(run) : Failure(new(ScheduledReportOutcome.RunNotFound));

		[HttpGet("/api/scheduled-reports/runs/{runId:int}/file")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "text/csv")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
		public async Task<IActionResult> GetReportRunFile([FromRoute] int runId, CancellationToken cancellationToken)
		{
			if (await mReports.FileAsync(CompanyId, UserId, runId, cancellationToken) is not { } file) return Failure(new(ScheduledReportOutcome.RunNotFound));
			if (!mFiles.Available) return Fail(StatusCodes.Status503ServiceUnavailable, "FileStorageUnavailable", "File storage is not available.");
			var stream = mFiles.OpenRead(file.FileName);
			if (stream == null) return Fail(StatusCodes.Status404NotFound, "FileMissing", "The file of this report is missing.");
			Response.Headers.XContentTypeOptions = "nosniff";
			Response.Headers.CacheControl = "private, no-store";
			return File(stream, "text/csv; charset=utf-8", file.DownloadName);
		}

		/// <summary>The configured address of the portal, or the caller's origin when the API's own CORS list allows it.</summary>
		private string? PortalUrl()
		{
			var url = mPortal.PortalBaseUrl;
			if (string.IsNullOrWhiteSpace(url))
			{
				var origin = Request.Headers.Origin.FirstOrDefault()?.TrimEnd('/');
				var allowed = mConfiguration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
				url = origin != null && allowed.Any(o => o.Trim().TrimEnd('/') == origin) ? origin : null;
			}
			url = url?.Trim().TrimEnd('/');
			return url is { Length: > 0 and <= db_model.ScheduledReports.ScheduledReportLimits.Url } && Uri.TryCreate(url, UriKind.Absolute, out var uri)
				&& (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? url : null;
		}

		private async Task<IActionResult> AnswerAsync(ScheduledReportResult result, CancellationToken cancellationToken) =>
			result.Outcome == ScheduledReportOutcome.Done ? Ok(await mReports.ReadAsync(CompanyId, UserId, result.Id, cancellationToken)) : Failure(result);

		private ObjectResult Failure(ScheduledReportResult result)
		{
			var code = result.Outcome.ToString();
			return result.Outcome switch
			{
				ScheduledReportOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the highlighted fields.", result.Errors!),
				ScheduledReportOutcome.ScheduleNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such schedule."),
				ScheduledReportOutcome.RunNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such report."),
				ScheduledReportOutcome.ScheduleChanged => Fail(StatusCodes.Status409Conflict, code, "Someone else changed this schedule. Open it again."),
				ScheduledReportOutcome.TooManySchedules => Fail(StatusCodes.Status409Conflict, code, "A company can have at most 100 scheduled reports."),
				ScheduledReportOutcome.PortalAddressMissing => Fail(StatusCodes.Status409Conflict, code, "The address of the portal is not known, so the report link cannot be made."),
				_ => throw new InvalidOperationException(),
			};
		}

		private readonly IScheduledReportsService mReports;
		private readonly IIncidentFileStore mFiles;
		private readonly JoinOptions mPortal;
		private readonly IConfiguration mConfiguration;
	}
}
