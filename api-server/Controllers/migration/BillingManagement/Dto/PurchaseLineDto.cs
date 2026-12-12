namespace api_server.BillingManagement
{
	/// <summary>A document line as the print view shows it.</summary>
	public class PurchaseLineDto
	{
		public required int Id { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required string Unit { get; set; }
		public required decimal Quantity { get; set; }
		public required decimal UnitPrice { get; set; }
		public required decimal LineAmount { get; set; }
		public required bool IsRecurring { get; set; }
	}
}
