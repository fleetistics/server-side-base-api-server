namespace api_server.BillingManagement
{
	/// <summary>One quote as the print view shows it.</summary>
	public class PurchaseQuoteDto : PurchaseQuoteListItemDto
	{
		/// <summary>The access fee text of the revision on screen; null when none.</summary>
		public string? AccessFeeNote { get; set; }
		public required string BuyerCompanyName { get; set; }
		public required string BuyerContactName { get; set; }
		public string? BuyerContactEmail { get; set; }
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal TaxAmount { get; set; }
		public string? CustomerNotes { get; set; }
		public required List<PurchaseLineDto> Lines { get; set; }
	}
}
