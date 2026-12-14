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
	}
}
