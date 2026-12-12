namespace api_server.BillingManagement
{
	/// <summary>All the buyer gets back: the number and the seller's name.</summary>
	public class QuickOrderResultDto
	{
		public required string QuoteNumber { get; set; }
		public required string SellerName { get; set; }
	}
}
