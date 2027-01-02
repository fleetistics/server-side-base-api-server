using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Dashboard
{
	/// <summary>
	/// The caller's saved dashboard layouts and the figures no other page's endpoint gives, for any signed-in user, always of the caller's company.
	/// Errors: 400 <c>ValidationFailed</c>, 404 <c>DashboardNotFound</c>.
	/// </summary>
	public class DashboardController(IDashboardLayoutService layouts, IDashboardFiguresService figures, IDashboardLifecycleService lifecycle) : AuthAPIController
	{
		private const string Layouts = "/api/dashboard/layouts";

		[HttpGet(Layouts)]
		[ProducesResponseType(typeof(List<DashboardLayoutDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLayouts(CancellationToken cancellationToken) => Ok(await layouts.ListAsync(CompanyId, UserId, cancellationToken));

		[HttpPut(Layouts + "/{dashboard}")]
		[ProducesResponseType(typeof(DashboardLayoutDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> SaveLayout([FromRoute] string dashboard, [FromBody] DashboardLayoutPutDto request, CancellationToken cancellationToken)
		{
			if (!layouts.Known(dashboard)) return NoDashboard();
			var errors = layouts.Check(request);
			if (errors.Count > 0) return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", errors);
			return Ok(await layouts.SaveAsync(CompanyId, UserId, dashboard, request, cancellationToken));
		}

		[HttpDelete(Layouts + "/{dashboard}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> ResetLayout([FromRoute] string dashboard, CancellationToken cancellationToken)
		{
			if (!layouts.Known(dashboard)) return NoDashboard();
			await layouts.ResetAsync(CompanyId, UserId, dashboard, cancellationToken);
			return NoContent();
		}

		[HttpGet("/api/dashboard/assets")]
		[ProducesResponseType(typeof(DashboardAssetsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetAssets(CancellationToken cancellationToken) => Ok(await figures.AssetsAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/dashboard/lifecycle")]
		[ProducesResponseType(typeof(LifecycleDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLifecycle(CancellationToken cancellationToken) => Ok(await lifecycle.FiguresAsync(CompanyId, UserId, cancellationToken));

		/// <summary><paramref name="filter"/>: all (also when unknown), target, due, soon, unknown-age or age-&lt;whole years&gt;.</summary>
		[HttpGet("/api/dashboard/lifecycle/assets")]
		[ProducesResponseType(typeof(LifecyclePageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLifecycleAssets([FromQuery] string? filter, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await lifecycle.AssetsAsync(CompanyId, UserId, filter, page, cancellationToken));

		[HttpGet("/api/dashboard/jobs")]
		[ProducesResponseType(typeof(DashboardJobsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobs(CancellationToken cancellationToken) => Ok(await figures.JobsAsync(CompanyId, cancellationToken));

		[HttpGet("/api/dashboard/jobs/list")]
		[ProducesResponseType(typeof(DashboardJobPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobList([FromQuery] DashboardJobQuery query, CancellationToken cancellationToken) => Ok(await figures.JobListAsync(CompanyId, query, cancellationToken));

		[HttpGet("/api/dashboard/job-progress")]
		[ProducesResponseType(typeof(DashboardJobProgressDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobProgress(CancellationToken cancellationToken) => Ok(await figures.JobProgressAsync(CompanyId, cancellationToken));

		[HttpGet("/api/dashboard/stock")]
		[ProducesResponseType(typeof(DashboardStockDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetStock(CancellationToken cancellationToken) => Ok(await figures.StockAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/dashboard/aging")]
		[ProducesResponseType(typeof(DashboardAgingDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetAging(CancellationToken cancellationToken) => Ok(await figures.AgingAsync(CompanyId, cancellationToken));

		[HttpGet("/api/dashboard/invoiced")]
		[ProducesResponseType(typeof(DashboardInvoicedDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetInvoiced(CancellationToken cancellationToken) => Ok(await figures.InvoicedAsync(CompanyId, cancellationToken));

		[HttpGet("/api/dashboard/revenue")]
		[ProducesResponseType(typeof(DashboardRevenueDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRevenue(CancellationToken cancellationToken) => Ok(await figures.RevenueAsync(CompanyId, cancellationToken));

		private IActionResult NoDashboard() => Fail(StatusCodes.Status404NotFound, "DashboardNotFound", "This dashboard does not exist.");
	}
}
