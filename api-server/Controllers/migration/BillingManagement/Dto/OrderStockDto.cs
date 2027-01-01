namespace api_server.BillingManagement
{
	public class OrderStockDto
	{
		public required int ProductId { get; set; }
		public required int Quantity { get; set; }
	}
}
