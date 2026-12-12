namespace db_model.BillingManagement
{
	/// <summary>One line of a <see cref="BillingDocument"/>. Sku, Name and Unit are copies of the product at the time the line was written.</summary>
	public class BillingDocumentLine
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		/// <summary>Order within the document, from 1.</summary>
		public int Position { get; set; }
		/// <summary>The product the line was made from; nullable for later free-text lines.</summary>
		public int? ProductId { get; set; }
		public string Sku { get; set; } = default!;
		public string Name { get; set; } = default!;
		public string? Description { get; set; }
		public string Unit { get; set; } = default!;
		public decimal Quantity { get; set; }
		public decimal UnitPrice { get; set; }
		/// <summary>round(Quantity x UnitPrice, 2), half away from zero.</summary>
		public decimal LineAmount { get; set; }
		/// <summary>Copied from the product when the line was made (recurring category, or a unit ending /mo or /yr); never re-derived.</summary>
		public bool IsRecurring { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
