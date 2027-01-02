namespace api_server.BillingManagement
{
	/// <summary>Figures over all open issues, never narrowed by the filters. Resolved issues are not counted.</summary>
	public class PaymentIssuesSummaryDto
	{
		public required int OpenIssues { get; set; }
		public required decimal PastDueTotal { get; set; }
		public required int Critical { get; set; }
		public required int SuspendedWithBalance { get; set; }
		/// <summary>Open order invoices not due yet; also counted in OpenIssues.</summary>
		public required int Watch { get; set; }
	}
}
