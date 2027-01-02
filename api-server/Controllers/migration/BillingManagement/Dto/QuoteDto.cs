namespace api_server.BillingManagement
{
	/// <summary>A whole quote: the list row plus lines, notes, totals and the stale-edit token.</summary>
	public class QuoteDto : QuoteListItemDto
	{
		public required string SellerName { get; set; }
		/// <summary>The percent copied from the seller's taxRate setting when the quote was created.</summary>
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal TaxAmount { get; set; }
		public string? CustomerNotes { get; set; }
		/// <summary>Never printed; the server returns it to every member of the seller company.</summary>
		public string? InternalNotes { get; set; }
		public required List<QuoteLineDto> Lines { get; set; }
		/// <summary>The exact version of the row: unix microseconds of LatestUpdate. Send it back unchanged on update and send; any difference means someone else saved first (409 QuoteChanged).</summary>
		public required long Version { get; set; }
	}
}
