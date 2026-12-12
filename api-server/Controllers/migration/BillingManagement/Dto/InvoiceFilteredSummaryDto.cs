namespace api_server.BillingManagement
{
	/// <summary>KPI figures over the invoices matching every filter of the list (before paging).</summary>
	public class InvoiceFilteredSummaryDto
	{
		public required int Invoices { get; set; }
		public required decimal Billed { get; set; }
		public required decimal Outstanding { get; set; }
		public required decimal PastDue { get; set; }
	}
}
