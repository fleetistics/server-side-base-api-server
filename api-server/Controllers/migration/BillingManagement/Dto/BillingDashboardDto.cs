namespace api_server.BillingManagement
{
	/// <summary>The seller's Billing Dashboard figures.</summary>
	public class BillingDashboardDto
	{
		public required int Range { get; set; }
		public required DateOnly Today { get; set; }
		public required decimal Mrr { get; set; }
		public decimal? MrrChangePct { get; set; }
		public required decimal AnnualRunRate { get; set; }
		public required int ActiveCharges { get; set; }
		public required decimal CompletedOrderRevenue { get; set; }
		public required int CompletedOrderCount { get; set; }
		public required decimal PastDueAmount { get; set; }
		public required int PastDueAccounts { get; set; }
		public required List<MrrPointDto> Trend { get; set; }
		public required List<RevenueSliceDto> RevenueByProduct { get; set; }
		public required List<TopAccountDto> TopAccounts { get; set; }
		public required BillingQualityDto Quality { get; set; }
	}
}
