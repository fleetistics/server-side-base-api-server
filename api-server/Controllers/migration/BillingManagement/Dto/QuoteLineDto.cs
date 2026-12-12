namespace api_server.BillingManagement
{
	/// <summary>One line of a quote. Sku, name and unit are the copies made when the line was written.</summary>
	public class QuoteLineDto
	{
		public required int Id { get; set; }
		public int? ProductId { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required string Unit { get; set; }
		public required decimal Quantity { get; set; }
		public required decimal UnitPrice { get; set; }
		public required decimal LineAmount { get; set; }
		/// <summary>Recurring (monthly or yearly) line: outside the document's Subtotal and Total, inside RecurringMonthly.</summary>
		public required bool IsRecurring { get; set; }
	}
}
