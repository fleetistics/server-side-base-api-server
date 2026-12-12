namespace api_server.BillingManagement
{
	/// <summary>A product as a buyer may see it. Never sent: wholesale price, vendor, service level, licenses, version, dates, IsActive.</summary>
	public class QuickOrderProductDto
	{
		public required int Id { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required short CategoryId { get; set; }
		public required string Unit { get; set; }
		/// <summary>The retail list price.</summary>
		public required decimal Price { get; set; }
		public required bool IsRecurring { get; set; }
		public required List<QuickOrderTierDto> Tiers { get; set; }
	}
}
