using Microsoft.AspNetCore.Mvc;

namespace api_server.Jobs
{
	/// <summary>The quotes, work orders and invoices of the jobs of the company of the session, read only; any signed-in user.</summary>
	public class JobDocumentsController(IJobDocumentService documents) : JobsAreaController
	{
		private const string Route = "/api/jobs/documents";

		/// <summary><c>stage</c>: quote, workorder, invoice, open-quotes, active-workorders, billed or outstanding; anything else is all.</summary>
		[HttpGet(Route)]
		[ProducesResponseType(typeof(JobDocumentPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobDocuments([FromQuery] string? stage, [FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await documents.ListAsync(CompanyId, stage, search, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet(Route + "/summary")]
		[ProducesResponseType(typeof(JobDocumentSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobDocumentSummary(CancellationToken cancellationToken) => Ok(await documents.SummaryAsync(CompanyId, cancellationToken));

		[HttpGet(Route + "/seller")]
		[ProducesResponseType(typeof(JobDocumentSellerDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobDocumentSeller(CancellationToken cancellationToken) => Ok(await documents.SellerAsync(CompanyId, cancellationToken));
	}
}
