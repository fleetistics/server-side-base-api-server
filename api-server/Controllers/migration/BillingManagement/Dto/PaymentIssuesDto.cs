namespace api_server.BillingManagement
{
	/// <summary>The seller's accounts with past due invoices.</summary>
	public class PaymentIssuesDto
	{
		public required DateOnly Today { get; set; }
		public required List<PaymentIssueRowDto> Items { get; set; }
		public required PaymentIssuesSummaryDto Summary { get; set; }
	}
}
