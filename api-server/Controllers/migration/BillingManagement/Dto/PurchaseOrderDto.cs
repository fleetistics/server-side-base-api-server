namespace api_server.BillingManagement
{
	/// <summary>One order as the print view shows it.</summary>
	public class PurchaseOrderDto : PurchaseOrderListItemDto
	{
		public string? BuyerContactName { get; set; }
		public string? BuyerContactEmail { get; set; }
		public required decimal TaxRate { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal DiscountPercent { get; set; }
		public required decimal DiscountAmount { get; set; }
		public string? ShippingMethodName { get; set; }
		public required decimal ShippingCost { get; set; }
		public string? ShipToAddress { get; set; }
		public required decimal TaxAmount { get; set; }
		public required string PaymentTermName { get; set; }
		public string? CustomerNotes { get; set; }
		public DateTime? ClosedAt { get; set; }
		public required List<PurchaseOrderLineDto> Lines { get; set; }
		/// <summary>The seller's today: progress is judged by it.</summary>
		public required DateOnly Today { get; set; }
		/// <summary>All issued invoices of the order, newest first.</summary>
		public required List<PurchaseInvoiceListItemDto> Invoices { get; set; }
	}
}
