namespace api_server.BillingManagement
{
	/// <summary>One wizard line. SKU, name, description and unit are copied from the product by the server. All rules are in OrderRules.</summary>
	public class OrderLineInDto
	{
		public int ProductId { get; set; }
		/// <summary>Whole, 1..1,000,000.</summary>
		public int Quantity { get; set; }
		/// <summary>The tier set to price by; null = the lowest unit that has tiers.</summary>
		public short? PricingUnitId { get; set; }
		/// <summary>Null = the server's price rule; a value (0..1,000,000, 2 decimals) is the user's override.</summary>
		public decimal? UnitPrice { get; set; }
	}
}
