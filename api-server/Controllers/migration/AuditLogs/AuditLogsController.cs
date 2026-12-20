using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.AuditLogs
{
	/// <summary>
	/// Admin &gt; Security &gt; Audit Log (read only). Everything is scoped to the token's company: a SiteOwner company also sees the System events, any other company only its own. Events are shown
	/// for the last 90 days. Errors are ProblemDetails; the <c>code</c> is InvalidDateRange or ValidationFailed (400, with field errors for Page and PageSize).
	/// An unknown category or user gives an empty page, not an error.
	/// </summary>
	public class AuditLogsController : AuthAPIController
	{
		public AuditLogsController(IAuditLogService service)
		{
			mService = service;
		}

		/// <summary>One page of events, newest first, with the total the filters match.</summary>
		[HttpGet("/api/audit-logs")]
		[ProducesResponseType(typeof(AuditLogPageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetList([FromQuery] AuditLogQuery query, CancellationToken cancellationToken)
		{
			var result = await mService.ListAsync(CompanyId, query, cancellationToken);
			return result.Outcome == AuditLogOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors);
		}

		/// <summary>The five tiles for the 90-day window; the filters do not change them.</summary>
		[HttpGet("/api/audit-logs/summary")]
		[ProducesResponseType(typeof(AuditLogSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSummary(CancellationToken cancellationToken) => Ok(await mService.SummaryAsync(CompanyId, cancellationToken));

		/// <summary>The categories and the people for the filter drop-downs.</summary>
		[HttpGet("/api/audit-logs/filters")]
		[ProducesResponseType(typeof(AuditLogFiltersDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetFilters(CancellationToken cancellationToken) => Ok(await mService.FiltersAsync(CompanyId, cancellationToken));

		/// <summary>Every event the filters match (at most 10,000) as <c>audit-log.csv</c>. Page and PageSize are ignored.</summary>
		[HttpGet("/api/audit-logs/export")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> Export([FromQuery] AuditLogQuery query, CancellationToken cancellationToken)
		{
			var result = await mService.ExportAsync(CompanyId, query, cancellationToken);
			return result.Outcome == AuditLogOutcome.Done ? File(result.Value!.Content, "text/csv; charset=utf-8", result.Value.FileName) : Failure(result.Outcome, result.Errors);
		}

		private ObjectResult Failure(AuditLogOutcome outcome, IDictionary<string, string[]>? errors) => outcome switch
		{
			AuditLogOutcome.InvalidDateRange => Fail(StatusCodes.Status400BadRequest, nameof(AuditLogOutcome.InvalidDateRange), "DateFrom must not be after DateTo."),
			AuditLogOutcome.ValidationFailed => FailFields(StatusCodes.Status400BadRequest, nameof(AuditLogOutcome.ValidationFailed), "Some of the values are not valid.", errors ?? new Dictionary<string, string[]>()),
			_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
		};

		private readonly IAuditLogService mService;
	}
}
