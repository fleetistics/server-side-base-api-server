namespace api_server.BillingManagement
{
	/// <summary>A whole order. <c>Total = Subtotal - DiscountAmount + ShippingCost + TaxAmount</c>; recurring lines are outside all of these.</summary>
	public class OrderDto : OrderListItemDto
	{
		/// <summary>The customer's purchase order number; several are separated by commas.</summary>
		public string? PurchaseOrderNumber { get; set; }
		/// <summary>The method the customer named at signing; null when not known.</summary>
		public string? PreferredPaymentMethod { get; set; }
		public required string SellerName { get; set; }
		public string? BuyerContactEmail { get; set; }
		/// <summary>Percent copied when the order was made.</summary>
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal DiscountPercent { get; set; }
		public required decimal DiscountAmount { get; set; }
		public short? ShippingMethodId { get; set; }
		public string? ShippingMethodName { get; set; }
		public required decimal ShippingCost { get; set; }
		public string? ShipToAddress { get; set; }
		public required decimal TaxAmount { get; set; }
		public required short PaymentTermId { get; set; }
		public required string PaymentTermName { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		/// <summary>UTC; set when the order is Completed or Cancelled.</summary>
		public DateTime? ClosedAt { get; set; }
		public string? ClosedByName { get; set; }
		public string? CancelReason { get; set; }
		/// <summary>The invoice made from this order (item 15), null while there is none.</summary>
		public int? InvoiceId { get; set; }
		public string? InvoiceNumber { get; set; }
		public required List<QuoteLineDto> Lines { get; set; }
		/// <summary>The creator of the source quote for a sales order (a signed order is written by the signer), else of the order.</summary>
		public string? PreparedByName { get; set; }
		/// <summary>The stored signature of the source quote, with the terms that were agreed.</summary>
		public string? SignedByName { get; set; }
		public DateTime? SignedAt { get; set; }
		public string? TermsTitle { get; set; }
		public string? TermsVersion { get; set; }
	}
}
