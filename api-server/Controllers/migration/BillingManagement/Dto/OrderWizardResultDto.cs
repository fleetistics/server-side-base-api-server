namespace api_server.BillingManagement
{
	public class OrderWizardResultDto
	{
		public required int QuoteId { get; set; }
		public required string QuoteNumber { get; set; }
		/// <summary>3 Accepted, or 1 Draft.</summary>
		public required short QuoteStatusId { get; set; }
		/// <summary>Null for a draft.</summary>
		public OrderDto? Order { get; set; }
	}
}
