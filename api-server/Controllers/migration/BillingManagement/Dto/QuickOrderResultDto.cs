namespace api_server.BillingManagement
{
	/// <summary>What the buyer gets back: the request's number and time, and the seller's name.</summary>
	public class QuickOrderResultDto
	{
		public required string QuoteNumber { get; set; }
		public required string SellerName { get; set; }
		public required int QuoteId { get; set; }
		public required DateTime RequestedAt { get; set; }
	}
}
