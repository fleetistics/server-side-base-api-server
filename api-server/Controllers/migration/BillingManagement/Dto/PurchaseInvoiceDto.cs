namespace api_server.BillingManagement
{
	/// <summary>One invoice as the print view shows it, with its valid payments.</summary>
	public class PurchaseInvoiceDto : PurchaseInvoiceListItemDto
	{
		/// <summary>The customer's purchase order number; several are separated by commas.</summary>
		public string? PurchaseOrderNumber { get; set; }
		/// <summary>The method the customer named at signing; null when not known.</summary>
		public string? PreferredPaymentMethod { get; set; }
		public required string BuyerName { get; set; }
		public string? BuyerAddress { get; set; }
		public string? BuyerContactName { get; set; }
		public string? BuyerContactEmail { get; set; }
		public required string PaymentTermName { get; set; }
		public required decimal TaxRate { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal DiscountPercent { get; set; }
		public required decimal DiscountAmount { get; set; }
		public required decimal ShippingCost { get; set; }
		public string? ShipToAddress { get; set; }
		public required decimal TaxAmount { get; set; }
		/// <summary>State and local tax, or the one line saying there is none; null for an invoice with one tax rate.</summary>
		public List<InvoiceTaxLineDto>? TaxLines { get; set; }
		public string? CustomerNotes { get; set; }
		public required decimal PaidAmount { get; set; }
		public required decimal WrittenOffAmount { get; set; }
		/// <summary>Where the seller is paid by check or bank transfer, as stored now; null when nothing is stored.</summary>
		public InvoiceRemitToDto? RemitTo { get; set; }
		public required List<PurchaseInvoiceLineDto> Lines { get; set; }
		public required List<PurchasePaymentDto> Payments { get; set; }
	}
}
