namespace api_server.BillingManagement
{
	/// <summary>One price tier, in and out. No id: the tiers of a product are replaced as a whole. ToQty absent = no upper limit.</summary>
	public class ProductTierDto
	{
		public short PricingUnitId { get; set; }
		public int FromQty { get; set; }
		public int? ToQty { get; set; }
		public decimal WholesalePrice { get; set; }
		public decimal RetailPrice { get; set; }
	}
}
