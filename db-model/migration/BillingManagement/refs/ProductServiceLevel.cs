namespace db_model.BillingManagement
{
	/// <summary>How a <see cref="Product"/> is licensed.</summary>
	public class ProductServiceLevel
	{
		/// <summary>One license for the whole account.</summary>
		public const short Account = 1;
		/// <summary>A seat count (<see cref="Product.MaxLicenses"/>).</summary>
		public const short PerUser = 2;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
