namespace api_server.BillingManagement
{
	/// <summary>An account with past due invoices. Stage: past-due, serious, critical, suspended.</summary>
	public class PaymentIssueRowDto
	{
		public required int BuyerCompanyId { get; set; }
		public required string AccountName { get; set; }
		public required string AccountNumber { get; set; }
		public required string Stage { get; set; }
		public required int InvoiceCount { get; set; }
		public required decimal PastDueAmount { get; set; }
		public required DateOnly OldestDueDate { get; set; }
		public required int OldestDaysPastDue { get; set; }
		public required bool IsSuspended { get; set; }
	}
}
