namespace api_server.BillingManagement
{
	/// <summary>A supplier the caller buys from.</summary>
	public class PurchaseSellerDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
	}
}
