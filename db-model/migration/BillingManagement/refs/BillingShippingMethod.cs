namespace db_model.BillingManagement
{
	/// <summary>How an order is shipped.</summary>
	public class BillingShippingMethod
	{
		public const short Ground = 1;
		public const short TwoDay = 2;
		public const short Overnight = 3;
		public const short Pickup = 4;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
