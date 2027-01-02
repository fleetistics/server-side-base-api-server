using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The seller's billing analytics for the Portal Admin accounting pages: the dashboard, the recurring charges table with its CSV, and Payment Issues. Reads, and resolving a payment issue. Any member may read and resolve; every query is scoped to the
	/// CompanyId of the token as the seller. A company that sells nothing, and the public company, get zeros and empty lists, never an error.
	/// Errors: 400 <c>ValidationFailed</c> (Range, Status, Sort, Page, PageSize, Stage).
	/// </summary>
	public class BillingAnalyticsController : AuthAPIController
	{
		public BillingAnalyticsController(IBillingDashboardService dashboard, IPaymentIssuesService issues)
		{
			mDashboard = dashboard;
			mIssues = issues;
		}

		/// <summary>MRR, annual run rate, completed order revenue and past due, the MRR trend of the range, this month's MRR by product, the top accounts and the billing quality figures. <c>range</c>: 3, 6 (default) or 12.</summary>
		[HttpGet("/api/billing/analytics/dashboard")]
		[ProducesResponseType(typeof(BillingDashboardDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetDashboard([FromQuery] BillingDashboardQuery query, CancellationToken cancellationToken) =>
			Ok(await mDashboard.GetDashboardAsync(CompanyId, query.Range, cancellationToken));

		/// <summary>
		/// One page of the seller's recurring charges. <c>search</c>: account, service, SKU, order number; <c>status</c>: all (default), active, stopped; <c>sort</c>: account (default), service, amount, since;
		/// <c>descending</c> default false; <c>page</c> from 1; <c>pageSize</c> 1..100 (default 25).
		/// </summary>
		[HttpGet("/api/billing/analytics/recurring-charges")]
		[ProducesResponseType(typeof(RecurringChargePageDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetRecurringCharges([FromQuery] RecurringChargeListQuery query, CancellationToken cancellationToken) =>
			Ok(await mDashboard.ListChargesAsync(CompanyId, query, cancellationToken));

		/// <summary>The same rows, all of them, as a CSV file (UTF-8 with a byte-order mark). Same query and the same 400 errors.</summary>
		[HttpGet("/api/billing/analytics/recurring-charges/export")]
		[Produces("text/csv")]
		[ProducesResponseType(StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> ExportRecurringCharges([FromQuery] RecurringChargeListQuery query, CancellationToken cancellationToken)
		{
			var (content, fileName) = await mDashboard.ExportChargesAsync(CompanyId, query, cancellationToken);
			return File(content, "text/csv; charset=utf-8", fileName);
		}

		/// <summary>The accounts with past due invoices. <c>stage</c>: all (default), past-due, serious, critical, suspended, watch, resolved; <c>search</c>: account name or number. Both only narrow the items, never the summary.</summary>
		[HttpGet("/api/billing/analytics/payment-issues")]
		[ProducesResponseType(typeof(PaymentIssuesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> GetPaymentIssues([FromQuery] PaymentIssuesQuery query, CancellationToken cancellationToken) =>
			Ok(await mIssues.GetAsync(CompanyId, query, cancellationToken));

		/// <summary>Marks a row as resolved. No invoice, balance or account status changes.</summary>
		[HttpPost("/api/billing/analytics/payment-issues/resolve")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ResolvePaymentIssue([FromBody] PaymentIssueMarkDto body, CancellationToken cancellationToken) =>
			Marked(await mIssues.MarkAsync(CompanyId, UserId, body, true, cancellationToken));

		[HttpPost("/api/billing/analytics/payment-issues/reopen")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ReopenPaymentIssue([FromBody] PaymentIssueMarkDto body, CancellationToken cancellationToken) =>
			Marked(await mIssues.MarkAsync(CompanyId, UserId, body, false, cancellationToken));

		private IActionResult Marked(bool done) => done ? NoContent() : Fail(StatusCodes.Status409Conflict, "IssueChanged", "This issue changed in the meantime. Read it again.");

		private readonly IBillingDashboardService mDashboard;
		private readonly IPaymentIssuesService mIssues;
	}
}
