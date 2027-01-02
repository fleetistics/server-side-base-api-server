namespace api_server.BillingManagement
{
	/// <summary>A whole invoice. <c>Total = Subtotal - DiscountAmount + ShippingCost + TaxAmount</c>. Once issued, the buyer fields are the copy made at Issue.</summary>
	public class InvoiceDto : InvoiceListItemDto
	{
		/// <summary>The customer's purchase order number; several are separated by commas.</summary>
		public string? PurchaseOrderNumber { get; set; }
		/// <summary>The method the customer named at signing; null when not known.</summary>
		public string? PreferredPaymentMethod { get; set; }
		/// <summary>The methods a payment may be recorded with; null = all of the settings' methods.</summary>
		public List<short>? PaymentMethodIds { get; set; }
		public required string SellerName { get; set; }
		public int? BuyerContactUserId { get; set; }
		public string? BuyerContactName { get; set; }
		public string? BuyerContactEmail { get; set; }
		public string? BuyerAddress { get; set; }
		/// <summary>True when the buyer fields are the copy made at Issue.</summary>
		public required bool IsSnapshot { get; set; }
		public required short PaymentTermId { get; set; }
		public required string PaymentTermName { get; set; }
		/// <summary>Percent copied when the invoice was made.</summary>
		public required decimal TaxRate { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal DiscountPercent { get; set; }
		public required decimal DiscountAmount { get; set; }
		public string? ShippingMethodName { get; set; }
		public required decimal ShippingCost { get; set; }
		public string? ShipToAddress { get; set; }
		public required decimal TaxAmount { get; set; }
		/// <summary>Null for an invoice with one tax rate.</summary>
		public InvoiceTaxDto? SalesTax { get; set; }
		/// <summary>A draft from before the company switched on its first state.</summary>
		public bool CanUseSalesTaxSettings { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		public DateTime? IssuedAt { get; set; }
		public string? IssuedByName { get; set; }
		public required decimal PaidAmount { get; set; }
		public required decimal WrittenOffAmount { get; set; }
		public DateTime? ClosedAt { get; set; }
		public string? ClosedByName { get; set; }
		/// <summary>The reason of a void or close.</summary>
		public string? Reason { get; set; }
		/// <summary>Where the seller is paid by check or bank transfer, as stored now; null when nothing is stored.</summary>
		public InvoiceRemitToDto? RemitTo { get; set; }
		public required List<InvoiceLineDto> Lines { get; set; }
		/// <summary>Newest first.</summary>
		public required List<InvoicePaymentDto> Payments { get; set; }
		/// <summary>Oldest first.</summary>
		public required List<InvoiceEventDto> Events { get; set; }
		/// <summary>The stale-edit token (unix microseconds of LatestUpdate).</summary>
		public required long Version { get; set; }
	}
}
