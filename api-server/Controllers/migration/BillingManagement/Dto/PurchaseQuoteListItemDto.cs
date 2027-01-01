namespace api_server.BillingManagement
{
	/// <summary>A quote as its buyer sees it. ShownStatus: requested, sent, expired, accepted, declined, withdrawn.</summary>
	public class PurchaseQuoteListItemDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		public required string ShownStatus { get; set; }
		/// <summary>Made on Quotes &amp; Orders: the buyer can sign it in the portal.</summary>
		public required bool IsSalesQuote { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required DateOnly ExpiryDate { get; set; }
		public required decimal Total { get; set; }
		public required decimal RecurringMonthly { get; set; }
		public int? OrderId { get; set; }
		public string? OrderNumber { get; set; }
		/// <summary>What is quoted, in line order.</summary>
		public required List<PurchaseItemDto> Items { get; set; }
		/// <summary>The name of the supplier's person who sent the quote.</summary>
		public string? SupplierContact { get; set; }
	}
}
