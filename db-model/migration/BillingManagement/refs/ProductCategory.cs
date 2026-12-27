namespace db_model.BillingManagement
{
	/// <summary>The category of a <see cref="Product"/>. The two facts drive other areas (recurring billing, stock).</summary>
	public class ProductCategory
	{
		public const short Subscription = 1;
		public const short Hardware = 2;
		public const short Service = 3;
		public const short Support = 4;
		public const short Fee = 5;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public bool IsRecurring { get; set; }
		public bool IsPhysical { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
