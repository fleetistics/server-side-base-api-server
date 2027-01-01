using api_server.Controllers.Base;
using db_model.SalesManagement;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SalesManagement
{
	/// <summary>The Sales reports of the company of the session, over what the user sees in Contacts.</summary>
	public class SalesReportsController(ISalesReportsService reports) : AuthAPIController
	{
		private const string Route = "/api/sales/reports";

		[HttpGet(Route + "/prospects")]
		[ProducesResponseType(typeof(SalesPipelineReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesProspectsReport([FromQuery] SalesReportQuery query, CancellationToken cancellationToken) =>
			Ok(await reports.PipelineAsync(CompanyId, UserId, PipelineStage.Prospect, query, cancellationToken));

		[HttpGet(Route + "/leads")]
		[ProducesResponseType(typeof(SalesPipelineReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesLeadsReport([FromQuery] SalesReportQuery query, CancellationToken cancellationToken) =>
			Ok(await reports.PipelineAsync(CompanyId, UserId, PipelineStage.Lead, query, cancellationToken));

		[HttpGet(Route + "/activity")]
		[ProducesResponseType(typeof(SalesActivityReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesActivityReport([FromQuery] SalesReportQuery query, CancellationToken cancellationToken) =>
			Ok(await reports.ActivityAsync(CompanyId, UserId, query, cancellationToken));

		[HttpGet(Route + "/sales")]
		[ProducesResponseType(typeof(SalesPerformanceReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesPerformanceReport(CancellationToken cancellationToken) =>
			Ok(await reports.PerformanceAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Route + "/funnel")]
		[ProducesResponseType(typeof(SalesFunnelReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesFunnelReport(CancellationToken cancellationToken) => Ok(await reports.FunnelAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Route + "/leaders")]
		[ProducesResponseType(typeof(List<SalesLeaderDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesLeadersReport(CancellationToken cancellationToken) => Ok(await reports.LeadersAsync(CompanyId, UserId, cancellationToken));
	}
}
