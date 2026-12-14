namespace api_server.BillingManagement
{
	/// <summary>Counts over the listed quotes.</summary>
	public class PurchaseQuoteSummaryDto
	{
		public required int AwaitingResponse { get; set; }
		public required int Accepted { get; set; }
		public required int Total { get; set; }
	}
}
