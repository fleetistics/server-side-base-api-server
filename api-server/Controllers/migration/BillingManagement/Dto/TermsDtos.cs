namespace api_server.BillingManagement
{
	/// <summary>One row of the seller's list. The note and the author are the seller's own: the detail has neither.</summary>
	public class TermsVersionRowDto
	{
		public required int Id { get; set; }
		public required string Title { get; set; }
		public required string Version { get; set; }
		public string? Note { get; set; }
		/// <summary>1 pasted text, 2 PDF.</summary>
		public required short SourceId { get; set; }
		public required long SizeBytes { get; set; }
		public required DateTime CreationDate { get; set; }
		public string? AuthorName { get; set; }
		public required bool IsCurrent { get; set; }
		/// <summary>Quotes signed under this version; each made an order.</summary>
		public required int OrdersSigned { get; set; }
	}

	/// <summary>One version as its seller and a customer with a quote on it read it.</summary>
	public class TermsVersionDto
	{
		public required int Id { get; set; }
		public required string SellerName { get; set; }
		public required string Title { get; set; }
		public required string Version { get; set; }
		public required short SourceId { get; set; }
		public required long SizeBytes { get; set; }
		public required DateTime CreationDate { get; set; }
		/// <summary>Pasted text only.</summary>
		public string? Text { get; set; }
	}

	public class TermsTextCreateDto
	{
		public string? Title { get; set; }
		public string? Version { get; set; }
		public string? Note { get; set; }
		public string? Text { get; set; }
	}

	public class TermsPdfCreateRequest
	{
		public string? Title { get; set; }
		public string? Version { get; set; }
		public string? Note { get; set; }
		public IFormFile? File { get; set; }
	}
}
