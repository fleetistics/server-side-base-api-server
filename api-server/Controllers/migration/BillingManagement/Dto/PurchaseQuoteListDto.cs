namespace api_server.BillingManagement
{
	/// <summary>The buyer's quotes.</summary>
	public class PurchaseQuoteListDto
	{
		public required List<PurchaseQuoteListItemDto> Items { get; set; }
		public required PurchaseQuoteSummaryDto Summary { get; set; }
	}
}
