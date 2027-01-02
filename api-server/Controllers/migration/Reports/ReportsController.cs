using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Reports
{
	/// <summary>
	/// The reports of the caller's company, for any signed-in user, as the pages they are based on. Errors: 400 <c>ValidationFailed</c>, <c>TooManyRows</c>; 404 <c>ReportNotFound</c>.
	/// </summary>
	public class ReportsController(IReportsService reports) : AuthAPIController
	{
		private const string Route = "/api/reports/{report}";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(ReportTableDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetReport([FromRoute] string report, [FromQuery] ReportQuery query, CancellationToken cancellationToken) =>
			Answer(await reports.TableAsync(CompanyId, UserId, report, query, false, cancellationToken), Ok);

		[HttpGet(Route + "/all")]
		[ProducesResponseType(typeof(ReportTableDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetReportRows([FromRoute] string report, [FromQuery] ReportQuery query, CancellationToken cancellationToken) =>
			Answer(await reports.TableAsync(CompanyId, UserId, report, query, true, cancellationToken), Ok);

		[HttpGet(Route + "/export")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> ExportReport([FromRoute] string report, [FromQuery] ReportQuery query, CancellationToken cancellationToken) =>
			Answer(await reports.ExportAsync(CompanyId, UserId, report, query, cancellationToken), csv => File(csv, "text/csv; charset=utf-8", $"{report}.csv"));

		[HttpGet("/api/reports/cost-of-ownership/monthly")]
		[ProducesResponseType(typeof(TcoReportDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetCostOfOwnership([FromQuery] TcoQuery query, CancellationToken cancellationToken) =>
			Answer(await reports.CostOfOwnershipAsync(CompanyId, UserId, query, cancellationToken), Ok);

		private IActionResult Answer<T>(ReportResult<T> result, Func<T, IActionResult> done) => result.Outcome switch
		{
			ReportOutcome.Done => done(result.Value!),
			ReportOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", result.Errors!),
			ReportOutcome.TooManyRows => Fail(StatusCodes.Status400BadRequest, "TooManyRows", result.Message!),
			ReportOutcome.CorporateOnly => Fail(StatusCodes.Status403Forbidden, "ReportCorporateOnly", "This report covers the whole company. Only people who see the whole company can open it."),
			ReportOutcome.ReportNotFound => Fail(StatusCodes.Status404NotFound, "ReportNotFound", "This report does not exist."),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
