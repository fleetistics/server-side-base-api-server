namespace api_server.BillingManagement
{
	/// <summary>Collection rate, average days to pay and invoices issued this month.</summary>
	public class BillingQualityDto
	{
		public decimal? CollectionRate { get; set; }
		public required int InvoicesDue { get; set; }
		public decimal? AverageDaysToPay { get; set; }
		public required int PaidInvoices { get; set; }
		public required int InvoicesIssuedMtd { get; set; }
		/// <summary>The last full month, and the same month a year earlier.</summary>
		public required DateOnly RetentionMonth { get; set; }
		public required DateOnly BaseMonth { get; set; }
		/// <summary>Percent. What the buyers billed in the base month are billed in the retention month, over what they were billed then. Null when either month has nothing billed.</summary>
		public decimal? NetRevenueRetention { get; set; }
		/// <summary>Percent of the buyers billed in the base month who have nothing in the retention month. Null like the above.</summary>
		public decimal? ChurnRate { get; set; }
	}
}
