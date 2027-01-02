namespace api_server.BillingManagement
{
	/// <summary>One account of the seller's book, with its billing settings and its people.</summary>
	public class OrderAccountDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		public required string AccountNumber { get; set; }
		/// <summary>The billing location's city, else the first job site's, else null.</summary>
		public string? City { get; set; }
		public required bool TaxExempt { get; set; }
		public required decimal DiscountPercent { get; set; }
		public required short PaymentTermId { get; set; }
		public bool PurchaseOrdersAllowed { get; set; }
		/// <summary>Active people of the company in the seller's Contacts that the caller can see, by name, at most 200.</summary>
		public required List<OrderContactDto> Contacts { get; set; }
	}
}
