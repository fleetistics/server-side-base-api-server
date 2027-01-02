namespace api_server.BillingManagement
{
	/// <summary>What the invoice forms need: today in the seller's zone, the rate about to be copied, the payment methods and the terms.</summary>
	public class InvoiceSettingsDto
	{
		public required DateOnly Today { get; set; }
		public required string TimeZoneId { get; set; }
		/// <summary>Percent (7.5 means 7.5 %).</summary>
		public required decimal TaxRate { get; set; }
		public required bool TaxRateIsSet { get; set; }
		/// <summary>The company charges tax by state: its one rate is not used.</summary>
		public bool UsesStateRules { get; set; }
		public required List<OrderLookupItemDto> PaymentMethods { get; set; }
		public required List<OrderLookupItemDto> PaymentTerms { get; set; }
	}
}
