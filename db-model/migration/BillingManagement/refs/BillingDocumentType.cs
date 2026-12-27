namespace db_model.BillingManagement
{
	/// <summary>What a <see cref="BillingDocument"/> is. Payments (item 15) have their own table but use the Payment type for their numbers.</summary>
	public class BillingDocumentType
	{
		public const short Quote = 1;
		public const short Order = 2;
		public const short Invoice = 3;
		public const short Payment = 4;
		/// <summary>An order to a vendor (Inventory); it only takes its number here.</summary>
		public const short PurchaseOrder = 5;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>The number prefix: Q, SO, INV, PAY, PO.</summary>
		public string Prefix { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
