namespace db_model.BillingManagement
{
	/// <summary>One quantity break of a <see cref="Product"/> for one pricing unit. The set of tiers is replaced as a whole on every save. The seller is the parent product's.</summary>
	public class PriceTier
	{
		public int Id { get; set; }
		public int ProductId { get; set; }
		public short PricingUnitId { get; set; }
		public int FromQty { get; set; }
		/// <summary>Null = no upper limit.</summary>
		public int? ToQty { get; set; }
		public decimal WholesalePrice { get; set; }
		public decimal RetailPrice { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
