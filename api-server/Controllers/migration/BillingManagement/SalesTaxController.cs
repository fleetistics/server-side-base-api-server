using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The sales tax settings and report of the caller's company (the seller). Any member may read and write, as for its invoices; every query is scoped to the CompanyId of the token.
	/// Errors: 400 <c>ValidationFailed</c>, <c>NoCompany</c>; 409 <c>SalesTaxChanged</c>, <c>SalesTaxNothingChanged</c>.
	/// </summary>
	public class SalesTaxController(ISalesTaxService salesTax) : AuthAPIController
	{
		private const string Route = "/api/billing/sales-tax";

		[HttpGet(Route + "/settings")]
		[ProducesResponseType(typeof(SalesTaxSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesTaxSettings(CancellationToken cancellationToken) => Ok(await salesTax.GetAsync(CompanyId, cancellationToken));

		[HttpPut(Route + "/settings")]
		[ProducesResponseType(typeof(SalesTaxSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveSalesTaxSettings([FromBody] SalesTaxSaveDto body, CancellationToken cancellationToken)
		{
			var result = await salesTax.SaveAsync(CompanyId, UserId, SessionId, HttpContext.Connection.RemoteIpAddress?.ToString(), body, cancellationToken);
			switch (result.Outcome)
			{
				case SalesTaxOutcome.Done: return Ok(result.Value);
				case SalesTaxOutcome.Invalid:
					foreach (var (field, messages) in result.Errors!)
						foreach (var message in messages) ModelState.AddModelError(field, message);
					return ValidationProblem(ModelState);
				case SalesTaxOutcome.Changed: return Problem(statusCode: StatusCodes.Status409Conflict, title: "SalesTaxChanged", detail: "These settings changed meanwhile. Reload and try again.");
				case SalesTaxOutcome.NothingChanged: return Problem(statusCode: StatusCodes.Status409Conflict, title: "SalesTaxNothingChanged", detail: "Nothing has changed.");
				default: return Problem(statusCode: StatusCodes.Status400BadRequest, title: "NoCompany", detail: "Sales tax is set up by a company.");
			}
		}

		[HttpGet(Route + "/log")]
		[ProducesResponseType(typeof(SalesTaxLogDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesTaxLog([FromQuery] bool all, CancellationToken cancellationToken) => Ok(await salesTax.LogAsync(CompanyId, all, cancellationToken));

		[HttpGet(Route + "/report")]
		[ProducesResponseType(typeof(SalesTaxReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSalesTaxReport([FromQuery] SalesTaxReportQuery query, CancellationToken cancellationToken) => Ok(await salesTax.ReportAsync(CompanyId, query, cancellationToken));

		[HttpGet(Route + "/report/export")]
		[Produces("text/csv")]
		[ProducesResponseType(StatusCodes.Status200OK)]
		public async Task<IActionResult> ExportSalesTaxReport([FromQuery] SalesTaxReportQuery query, CancellationToken cancellationToken)
		{
			var (content, fileName) = await salesTax.ExportAsync(CompanyId, query, cancellationToken);
			return File(content, "text/csv; charset=utf-8", fileName);
		}
	}
}
