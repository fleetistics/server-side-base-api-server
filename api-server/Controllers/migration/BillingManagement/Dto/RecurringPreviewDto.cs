namespace api_server.BillingManagement
{
	/// <summary>What a run of the month would make now. At most 200 buyers; HasMore says there are others.</summary>
	public class RecurringPreviewDto
	{
		/// <summary>The seller charges tax by state: monthly invoices start without it.</summary>
		public bool UsesStateRules { get; set; }
		public required DateOnly Month { get; set; }
		public required List<RecurringPreviewInvoiceDto> Invoices { get; set; }
		public required bool HasMore { get; set; }
		/// <summary>The application access fee in these drafts.</summary>
		public decimal AccessFee { get; set; }
	}

	/// <summary>One draft the run would make. A buyer with older plans and sales plans appears twice.</summary>
	public class RecurringPreviewInvoiceDto
	{
		public required int BuyerCompanyId { get; set; }
		public required string BuyerName { get; set; }
		public required List<string> OrderNumbers { get; set; }
		public required List<RecurringPreviewLineDto> Lines { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal TaxAmount { get; set; }
		public required decimal Total { get; set; }
		/// <summary>The application access fee in this draft.</summary>
		public decimal AccessFee { get; set; }
		/// <summary>Why this buyer has no access fee, when staff should know; null otherwise.</summary>
		public string? AccessFeeNote { get; set; }
	}

	public class RecurringPreviewLineDto
	{
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required decimal Amount { get; set; }
		/// <summary>A month before the one run, or first days older than the month before it: not billed earlier.</summary>
		public required bool IsLate { get; set; }
		/// <summary>The days before the first full month.</summary>
		public required bool IsFirstDays { get; set; }
	}
}
