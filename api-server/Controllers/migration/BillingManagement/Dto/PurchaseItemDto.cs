namespace api_server.BillingManagement
{
	/// <summary>One line of a list row: what and how many.</summary>
	public class PurchaseItemDto
	{
		public required decimal Quantity { get; set; }
		public required string Name { get; set; }
	}
}
