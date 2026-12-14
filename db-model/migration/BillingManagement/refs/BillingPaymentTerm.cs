namespace db_model.BillingManagement
{
	/// <summary>Payment terms of an account and of an order. Same ids as Contacts' <c>PaymentTerm</c>, in a table of its own because that one has no seeded rows in the model.</summary>
	public class BillingPaymentTerm
	{
		public const short DueOnReceipt = 1;
		public const short Net15 = 2;
		public const short Net30 = 3;
		public const short Net45 = 4;
		public const short Net60 = 5;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
