namespace api_server.BillingManagement
{
	public class OrderListDto
	{
		public required List<OrderListItemDto> Items { get; set; }
		public required OrderSummaryDto Summary { get; set; }
	}
}
