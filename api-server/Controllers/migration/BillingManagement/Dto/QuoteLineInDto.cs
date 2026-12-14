namespace api_server.BillingManagement
{
	/// <summary>One line of the quote form. Sku, name and unit are copied from the product by the server. All rules are in QuoteRules.Check.</summary>
	public class QuoteLineInDto
	{
		/// <summary>An existing line of this quote that this row continues (update only); omit for a new line.</summary>
		public int? LineId { get; set; }
		public int ProductId { get; set; }
		/// <summary>At most 500 after trimming; blank = none.</summary>
		public string? Description { get; set; }
		/// <summary>Above 0, at most 1,000,000, at most 2 decimals.</summary>
		public decimal Quantity { get; set; }
		/// <summary>0..1,000,000, at most 2 decimals.</summary>
		public decimal UnitPrice { get; set; }
	}
}
