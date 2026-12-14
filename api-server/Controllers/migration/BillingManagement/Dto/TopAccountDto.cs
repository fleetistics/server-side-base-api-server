namespace api_server.BillingManagement
{
	/// <summary>A buyer by active MRR.</summary>
	public class TopAccountDto
	{
		public required int BuyerCompanyId { get; set; }
		public required string Name { get; set; }
		public required decimal Mrr { get; set; }
	}
}
