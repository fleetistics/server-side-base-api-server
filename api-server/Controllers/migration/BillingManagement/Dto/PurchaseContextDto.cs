namespace api_server.BillingManagement
{
	/// <summary>What the buyer pages need to know about the caller's company: whether it is a seller too, and the sellers it buys from.</summary>
	public class PurchaseContextDto
	{
		public required bool IsSeller { get; set; }
		public required List<PurchaseSellerDto> Sellers { get; set; }
	}
}
