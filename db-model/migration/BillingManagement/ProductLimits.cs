namespace db_model.BillingManagement
{
	/// <summary>Text lengths, counts and ranges of <see cref="Product"/> and <see cref="PriceTier"/>, shared by the DTOs (api-server) and the column configuration (main-database).</summary>
	public static class ProductLimits
	{
		public const int Sku = 40;
		public const int Name = 120;
		public const int Description = 500;
		public const int Unit = 30;
		public const int VendorContact = 120;
		public const int VendorPhone = 40;
		public const int MaxTiers = 20;
		public const decimal MaxPrice = 1_000_000.00m;
		public const int MaxQty = 1_000_000;
		public const int MaxLicenses = 10_000;
		public const int RawSlack = 200;
	}
}
