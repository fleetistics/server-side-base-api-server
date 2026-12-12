namespace api_server.BillingManagement
{
	/// <summary>An invoice as its buyer sees it. ShownStatus: open, partial, paid, past-due, void, closed.</summary>
	public class PurchaseInvoiceListItemDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		public required string ShownStatus { get; set; }
		public required string SourceKind { get; set; }
		public int? SourceOrderId { get; set; }
		public string? SourceOrderNumber { get; set; }
		public DateOnly? BilledMonth { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required DateOnly DueDate { get; set; }
		public required decimal Total { get; set; }
		public required decimal Balance { get; set; }
		public int? DaysPastDue { get; set; }
	}
}
