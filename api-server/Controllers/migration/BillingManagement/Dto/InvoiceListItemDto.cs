namespace api_server.BillingManagement
{
	/// <summary>One invoice of the list (no lines).</summary>
	public class InvoiceListItemDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		/// <summary>1 Draft, 8 Issued, 9 Void, 10 Closed.</summary>
		public required short StatusId { get; set; }
		/// <summary>Computed, never stored: draft, open, partial, paid, past-due, void, closed.</summary>
		public required string ShownStatus { get; set; }
		public required int BuyerCompanyId { get; set; }
		/// <summary>The copy made at Issue once issued, else the live company name.</summary>
		public required string BuyerName { get; set; }
		/// <summary>order, recurring, job, sales or manual.</summary>
		public required string SourceKind { get; set; }
		/// <summary>The quote a Sales invoice was made from.</summary>
		public string? QuoteNumber { get; set; }
		public int? SourceOrderId { get; set; }
		public string? SourceOrderNumber { get; set; }
		/// <summary>The job of an invoice made from a job.</summary>
		public int? JobId { get; set; }
		public int? JobNumber { get; set; }
		/// <summary>First day of the billed month of a recurring invoice.</summary>
		public DateOnly? BilledMonth { get; set; }
		/// <summary>Null for a draft.</summary>
		public DateOnly? IssueDate { get; set; }
		public DateOnly? DueDate { get; set; }
		public required decimal Total { get; set; }
		/// <summary>Total - PaidAmount - WrittenOffAmount; 0 for a draft and a void invoice.</summary>
		public required decimal Balance { get; set; }
		public int? DaysPastDue { get; set; }
		public required bool IsArchived { get; set; }
	}
}
