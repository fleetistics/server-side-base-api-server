namespace api_server.BillingManagement
{
	/// <summary>One line of an invoice. Sku, name and unit are copies. Every line of an invoice is billed.</summary>
	public class InvoiceLineDto
	{
		public required int Id { get; set; }
		public int? ProductId { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required string Unit { get; set; }
		public required decimal Quantity { get; set; }
		public required decimal UnitPrice { get; set; }
		public required decimal LineAmount { get; set; }
	}
}
