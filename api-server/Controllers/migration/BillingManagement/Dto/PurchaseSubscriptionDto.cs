namespace api_server.BillingManagement
{
	/// <summary>The buyer's recurring charges from one seller.</summary>
	public class PurchaseSubscriptionDto
	{
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		public required decimal MonthlyTotal { get; set; }
		public required decimal Licenses { get; set; }
		public required int ActiveCount { get; set; }
		public required List<PurchaseChargeDto> Charges { get; set; }
	}
}
