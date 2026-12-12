namespace api_server.BillingManagement
{
	public class OrderSummaryDto
	{
		/// <summary>The seller's quotes in Draft or Sent.</summary>
		public required int OpenQuotes { get; set; }
		public required int OpenOrders { get; set; }
		public required int CompletedOrders { get; set; }
		/// <summary>Sum of RecurringMonthly of the Open and Completed orders.</summary>
		public required decimal RecurringAdded { get; set; }
	}
}
