namespace api_server.BillingManagement
{
	/// <summary>What the quote dialog needs on each open: the rate about to be copied and the seller's calendar day.</summary>
	public class QuoteSettingsDto
	{
		/// <summary>Percent (7.5 means 7.5 %); 0 when no valid rate is set.</summary>
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		/// <summary>False when the company (and the global default) has no valid taxRate: the page shows "No tax rate set".</summary>
		public required bool TaxRateIsSet { get; set; }
		/// <summary>Today in the seller's time zone.</summary>
		public required DateOnly Today { get; set; }
		public required string TimeZoneId { get; set; }
	}
}
