namespace api_server.BillingManagement
{
	/// <summary>One quote of the list (no lines).</summary>
	public class QuoteListItemDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		/// <summary>1 Draft, 2 Sent, 3 Accepted, 4 Declined. Expired is not a status: see <see cref="IsExpired"/>.</summary>
		public required short StatusId { get; set; }
		/// <summary>Sent and the expiry date is before today in the seller's time zone.</summary>
		public required bool IsExpired { get; set; }
		public required int BuyerCompanyId { get; set; }
		public required string BuyerCompanyName { get; set; }
		public required int BuyerContactUserId { get; set; }
		public required string BuyerContactName { get; set; }
		public string? BuyerContactEmail { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required DateOnly ExpiryDate { get; set; }
		/// <summary>The one-time total: recurring lines are not in it.</summary>
		public required decimal Total { get; set; }
		/// <summary>Monthly total of the recurring lines (yearly lines divided by 12); 0 when none.</summary>
		public required decimal RecurringMonthly { get; set; }
		/// <summary>A draft made by a customer through Quick Order.</summary>
		public required bool IsCustomerRequest { get; set; }
		/// <summary>The order made from this quote, when there is one.</summary>
		public int? OrderId { get; set; }
		public string? OrderNumber { get; set; }
		/// <summary>Number of lines, and the sum of their quantities.</summary>
		public int LineCount { get; set; }
		public decimal Units { get; set; }
		/// <summary>A signature is stored for the quote.</summary>
		public bool IsSigned { get; set; }
	}
}
