namespace api_server.BillingManagement
{
	public class QuoteRequestItemDto
	{
		public required int ProductId { get; set; }
		public required string Name { get; set; }
		public required decimal Quantity { get; set; }
	}

	/// <summary>One request of a customer for a quote.</summary>
	public class QuoteRequestDto
	{
		public required int Id { get; set; }
		public required long Version { get; set; }
		/// <summary>sent, preparing, quoted or closed.</summary>
		public required string State { get; set; }
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		public required int BuyerCompanyId { get; set; }
		public required string AccountName { get; set; }
		public required string RequestedByName { get; set; }
		public required string Need { get; set; }
		public int? Vehicles { get; set; }
		public DateOnly? NeededBy { get; set; }
		public string? SourceOrderNumber { get; set; }
		public required List<QuoteRequestItemDto> Items { get; set; }
		/// <summary>The quote made for it: for the seller from the draft on, for the customer once it was sent.</summary>
		public int? QuoteId { get; set; }
		public string? QuoteNumber { get; set; }
		public string? CloseNote { get; set; }
		public DateTime? ClosedAt { get; set; }
		public required DateTime CreationDate { get; set; }
	}

	public class QuoteRequestPageDto
	{
		/// <summary>The seller a new request goes to.</summary>
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		public required List<QuickOrderSellerDto> Sellers { get; set; }
		/// <summary>The seller's calendar day.</summary>
		public required DateOnly Today { get; set; }
		/// <summary>The company's requests to every seller, newest first.</summary>
		public required List<QuoteRequestDto> Items { get; set; }
	}

	public class QuoteRequestWriteDto
	{
		public int? SellerCompanyId { get; set; }
		public string? Need { get; set; }
		public int? Vehicles { get; set; }
		public DateOnly? NeededBy { get; set; }
	}

	public class QuoteRequestCloseDto
	{
		public long Version { get; set; }
		public string? Note { get; set; }
	}

	/// <summary>What "Start quote" opens the quote window with. Prices are taken from today's catalog by the window.</summary>
	public class QuoteRequestStartDto
	{
		public required QuoteRequestDto Request { get; set; }
		public required int ContactUserId { get; set; }
		public required List<SalesLineInDto> Lines { get; set; }
		/// <summary>Products of the request that can't be quoted now.</summary>
		public required List<string> LeftOut { get; set; }
	}
}
