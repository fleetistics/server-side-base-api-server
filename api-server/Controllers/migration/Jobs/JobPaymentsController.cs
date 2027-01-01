using Microsoft.AspNetCore.Mvc;

namespace api_server.Jobs
{
	/// <summary>
	/// The payments received for job invoices of the company of the session; any signed-in user. Read only: payments are recorded and voided on the invoice.
	/// </summary>
	public class JobPaymentsController(IJobPaymentService payments) : JobsAreaController
	{
		private const string Route = "/api/jobs/payments";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(JobPaymentPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobPayments([FromQuery] short? methodId, [FromQuery] string? search, [FromQuery] int page = 1,
			[FromQuery] bool thisMonth = false, [FromQuery] bool counted = false, CancellationToken cancellationToken = default) =>
			Ok(await payments.ListAsync(CompanyId, methodId, thisMonth, counted, search, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet(Route + "/summary")]
		[ProducesResponseType(typeof(JobPaymentSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobPaymentSummary(CancellationToken cancellationToken) => Ok(await payments.SummaryAsync(CompanyId, cancellationToken));

		[HttpGet(Route + "/export")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "text/csv")]
		public async Task<IActionResult> ExportJobPayments([FromQuery] short? methodId, [FromQuery] string? search,
			[FromQuery] bool thisMonth = false, [FromQuery] bool counted = false, CancellationToken cancellationToken = default) =>
			File(await payments.ExportAsync(CompanyId, methodId, thisMonth, counted, search, cancellationToken), "text/csv; charset=utf-8", "job-payments.csv");
	}
}
