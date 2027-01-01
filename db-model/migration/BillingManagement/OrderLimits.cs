namespace db_model.BillingManagement
{
	/// <summary>Lengths, counts and ranges of orders and Quick Order, shared by the DTOs (api-server) and the column configuration (main-database). Quantity and price caps are <see cref="QuoteLimits"/>'.</summary>
	public static class OrderLimits
	{
		public const int CancelReason = 500;
		public const int ShipToAddress = 500;
		public const decimal MaxShipping = ProductLimits.MaxPrice;
		public const int AccountSearch = 100;
		public const int AccountLimitDefault = 20;
		public const int AccountLimitMax = 50;
		public const int AccountContactsMax = 200;
		public const int QuickLocation = 300;
		public const int QuickContactName = 120;
		public const int QuickCompany = 120;
		public const int QuickEmail = 254;
		public const int QuickPhone = 40;
		public const int QuickNotes = 1000;
		/// <summary>Open draft customer requests of one buyer company with one seller.</summary>
		public const int QuickOpenRequests = 20;
		public const int PaymentTermName = 30;
	}
}
