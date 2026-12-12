namespace api_server.BillingManagement
{
	/// <summary>The buyer's orders.</summary>
	public class PurchaseOrderListDto
	{
		public required List<PurchaseOrderListItemDto> Items { get; set; }
		public required PurchaseOrderSummaryDto Summary { get; set; }
	}
}
