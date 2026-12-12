namespace api_server.BillingManagement
{
	/// <summary>A retail quantity break. The wholesale price is never sent.</summary>
	public class QuickOrderTierDto
	{
		public required short PricingUnitId { get; set; }
		public required int FromQty { get; set; }
		public int? ToQty { get; set; }
		/// <summary>The retail price.</summary>
		public required decimal Price { get; set; }
	}
}
