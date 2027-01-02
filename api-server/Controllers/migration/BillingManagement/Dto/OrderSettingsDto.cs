namespace api_server.BillingManagement
{
	/// <summary>What the New Order wizard needs on opening: the rate about to be copied, the seller's calendar day and the two reference lists.</summary>
	public class OrderSettingsDto
	{
		/// <summary>Percent (7.5 means 7.5 %); 0 when no valid rate is set.</summary>
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public required bool TaxRateIsSet { get; set; }
		/// <summary>Today in the seller's time zone.</summary>
		public required DateOnly Today { get; set; }
		public required string TimeZoneId { get; set; }
		public required List<OrderLookupItemDto> ShippingMethods { get; set; }
		public required List<OrderLookupItemDto> PaymentTerms { get; set; }
		/// <summary>What the company has in stock, for the products with a stock item.</summary>
		public required List<OrderStockDto> Stock { get; set; }
	}
}
