namespace api_server.BillingManagement
{
	/// <summary>One order as the print view shows it.</summary>
	public class PurchaseOrderDto : PurchaseOrderListItemDto
	{
		/// <summary>The customer's purchase order number; several are separated by commas.</summary>
		public string? PurchaseOrderNumber { get; set; }
		/// <summary>The method the customer named at signing; null when not known.</summary>
		public string? PreferredPaymentMethod { get; set; }
		/// <summary>Empty when there are none.</summary>
		public List<ShipmentDto> Shipments { get; set; } = [];
		/// <summary>Null when none were entered.</summary>
		public SalesSiteDto? Site { get; set; }
		/// <summary>"required", "optional" or "none"; null for an order that is not a sales order.</summary>
		public string? SiteMode { get; set; }
		public string? BuyerContactName { get; set; }
		public string? BuyerContactEmail { get; set; }
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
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
