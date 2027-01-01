namespace api_server.BillingManagement
{
	/// <summary>One order of the list (no lines).</summary>
	public class OrderListItemDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		/// <summary>5 Open, 6 Completed, 7 Cancelled.</summary>
		public required short StatusId { get; set; }
		public required int BuyerCompanyId { get; set; }
		public required string BuyerCompanyName { get; set; }
		public int? BuyerContactUserId { get; set; }
		public string? BuyerContactName { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required int SourceQuoteId { get; set; }
		public required string SourceQuoteNumber { get; set; }
		/// <summary>The one-time total: recurring lines are not in it.</summary>
		public required decimal Total { get; set; }
		public required decimal RecurringMonthly { get; set; }
		/// <summary>Number of lines, and the sum of their quantities.</summary>
		public int LineCount { get; set; }
		public decimal Units { get; set; }
		/// <summary>The order's invoice that is not void.</summary>
		public string? LatestInvoiceNumber { get; set; }
		/// <summary>A signature is stored for the source quote.</summary>
		public bool IsSigned { get; set; }
		/// <summary>paid, partial or unpaid, from the issued invoice; empty without one.</summary>
		public string? Payment { get; set; }
	}
}
