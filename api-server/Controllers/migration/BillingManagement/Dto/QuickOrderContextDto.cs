namespace api_server.BillingManagement
{
	public class QuickOrderContextDto
	{
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		/// <summary>Every book the caller's company is in, oldest first (one today).</summary>
		public required List<QuickOrderSellerDto> Sellers { get; set; }
		public required QuickOrderContactDto Contact { get; set; }
		public required List<OrderLookupItemDto> Categories { get; set; }
		public required List<OrderLookupItemDto> PricingUnits { get; set; }
		public required List<QuickOrderProductDto> Products { get; set; }
	}
}
