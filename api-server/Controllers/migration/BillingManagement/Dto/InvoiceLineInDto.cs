namespace api_server.BillingManagement
{
	/// <summary>One line of the invoice form. The rules are in InvoiceRules.</summary>
	public class InvoiceLineInDto
	{
		/// <summary>A product of the seller; null = a free-text line.</summary>
		public int? ProductId { get; set; }
		/// <summary>At most 120. Blank is allowed on save; filled from the product when one is set. Issue needs a name.</summary>
		public string? Name { get; set; }
		/// <summary>At most 500.</summary>
		public string? Description { get; set; }
		/// <summary>At most 30; blank = the product's unit, else ea.</summary>
		public string? Unit { get; set; }
		/// <summary>Above 0, at most 1,000,000, at most 2 decimals.</summary>
		public decimal Quantity { get; set; }
		/// <summary>0..1,000,000, at most 2 decimals.</summary>
		public decimal UnitPrice { get; set; }
	}
}
