namespace db_model.BillingManagement
{
	/// <summary>Lengths, counts and ranges of billing documents and quotes, shared by the DTOs (api-server) and the column configuration (main-database). Sku, name and unit lengths are the product's (<see cref="ProductLimits"/>).</summary>
	public static class QuoteLimits
	{
		public const int Number = 30;
		public const int Notes = 2000;
		public const int LineDescription = 500;
		public const int MaxLines = 100;
		public const decimal MaxQuantity = 1_000_000m;
		public const decimal MaxPrice = ProductLimits.MaxPrice;
		public const int FirstYear = 2000;
		public const int LastYear = 2099;
		public const int RawSlack = ProductLimits.RawSlack;
	}
}
