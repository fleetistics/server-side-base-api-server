namespace api_server.BillingManagement
{
	/// <summary>The KPI figures over the seller's whole book of invoices, not the filtered rows.</summary>
	public class InvoiceSummaryDto
	{
		public required decimal TotalOutstanding { get; set; }
		/// <summary>Issued invoices with a balance above 0.</summary>
		public required int OpenCount { get; set; }
		public required int PastDueCount { get; set; }
		public required decimal PastDueAmount { get; set; }
		/// <summary>Valid payments dated in the current month of the seller's zone.</summary>
		public required decimal PaidThisMonthAmount { get; set; }
		public required int PaidThisMonthCount { get; set; }
	}
}
