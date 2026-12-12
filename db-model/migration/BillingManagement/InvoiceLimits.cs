namespace db_model.BillingManagement
{
	/// <summary>Lengths, counts and ranges of invoices, payments and recurring billing, shared by the DTOs (api-server) and the column configuration (main-database). Notes, lines, quantity and price caps are <see cref="QuoteLimits"/>'.</summary>
	public static class InvoiceLimits
	{
		public const int Reason = 500;
		public const int PaymentReference = 100;
		public const int PaymentNote = 500;
		public const int Search = 100;
		public const int DefaultPageSize = 25;
		public const int MaxPageSize = 100;
		/// <summary>Buyers billed by one call of the recurring run.</summary>
		public const int RecurringBatch = 200;
		public const int MethodName = 40;
		public const int EventTypeName = 40;
		/// <summary>The issue-time copy of the buyer is cut to these, so Issue never fails on length.</summary>
		public const int BuyerName = 200;
		public const int BuyerAddress = 500;
		public const int BuyerContactName = 200;
		public const int BuyerContactEmail = 254;
		public const int EventNote = 500;
	}
}
