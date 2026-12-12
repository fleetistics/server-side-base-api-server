namespace api_server.BillingManagement
{
	/// <summary>A quote as its buyer sees it. ShownStatus: requested, sent, expired, accepted, declined.</summary>
	public class PurchaseQuoteListItemDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		public required string ShownStatus { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required DateOnly ExpiryDate { get; set; }
		public required decimal Total { get; set; }
		public required decimal RecurringMonthly { get; set; }
		public int? OrderId { get; set; }
		public string? OrderNumber { get; set; }
	}
}
