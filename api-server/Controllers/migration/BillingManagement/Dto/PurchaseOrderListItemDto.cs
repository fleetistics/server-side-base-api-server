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
		/// <summary>The order comes from a signed sales quote: it has progress to follow.</summary>
		public required bool IsSalesOrder { get; set; }
		/// <summary>What was ordered, in line order.</summary>
		public required List<PurchaseItemDto> Items { get; set; }
		/// <summary>Of an open sales order: delivered when all its hardware is, else shipped when all is, else empty.</summary>
		public string? Stage { get; set; }
	}
}
