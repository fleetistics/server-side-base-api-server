namespace api_server.BillingManagement
{
	/// <summary>KPI figures over all the buyer's visible invoices (after the seller filter only).</summary>
	public class PurchaseInvoiceSummaryDto
	{
		public required decimal BalanceDue { get; set; }
		public required decimal PastDueAmount { get; set; }
		public required int PastDueCount { get; set; }
		public required decimal PaidThisYear { get; set; }
	}
}
