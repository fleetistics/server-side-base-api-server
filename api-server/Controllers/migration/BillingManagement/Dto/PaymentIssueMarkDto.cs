namespace api_server.BillingManagement
{
	/// <summary>The row to resolve or reopen: an account's past due invoices, or one watched invoice.</summary>
	public class PaymentIssueMarkDto
	{
		public int BuyerCompanyId { get; set; }
		/// <summary>The invoice of a watch row; null for an account's past due row.</summary>
		public int? WatchInvoiceId { get; set; }
		/// <summary>The number of invoices the row on the screen stood for.</summary>
		public int InvoiceCount { get; set; }
	}
}
