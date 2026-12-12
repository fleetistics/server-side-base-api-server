namespace api_server.BillingManagement
{
	/// <summary>An order as its buyer sees it. ShownStatus: open, completed, cancelled. The invoice is given only once it is issued.</summary>
	public class PurchaseOrderListItemDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		public required string ShownStatus { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required int SourceQuoteId { get; set; }
		public required string SourceQuoteNumber { get; set; }
		public required decimal Total { get; set; }
		public required decimal RecurringMonthly { get; set; }
		public int? InvoiceId { get; set; }
		public string? InvoiceNumber { get; set; }
	}
}
