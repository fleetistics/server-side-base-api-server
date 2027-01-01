using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.SalesManagement
{
	/// <summary>The Sales dashboard, its open activities and the Sales invoices. An invoice is opened and paid through the Billing invoice endpoints.</summary>
	public class SalesOverviewController(ISalesOverviewService overview) : AuthAPIController
	{
		[HttpGet("/api/sales/dashboard")]
		[ProducesResponseType(typeof(SalesDashboardDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesDashboard(CancellationToken cancellationToken) => Ok(await overview.DashboardAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/sales/activities")]
		[ProducesResponseType(typeof(SalesActivityPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesActivities([FromQuery] SalesActivityListQuery query, CancellationToken cancellationToken) =>
			Ok(await overview.ActivitiesAsync(CompanyId, UserId, query, cancellationToken));

		[HttpGet("/api/sales/invoices")]
		[ProducesResponseType(typeof(SalesInvoicePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesInvoices([FromQuery] SalesInvoiceListQuery query, CancellationToken cancellationToken) =>
			Ok(await overview.InvoicesAsync(CompanyId, UserId, query, cancellationToken));
	}
}
