namespace api_server.BillingManagement
{
	/// <summary>One page of the buyer's invoices.</summary>
	public class PurchaseInvoiceListDto
	{
		public required List<PurchaseInvoiceListItemDto> Items { get; set; }
		public required int TotalMatching { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
		public required PurchaseInvoiceSummaryDto Summary { get; set; }
	}
}
