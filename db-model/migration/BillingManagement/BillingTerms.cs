namespace db_model.BillingManagement
{
	/// <summary>One version of the terms a company's customers agree to. Rows are only inserted: nothing changes or deletes one. The current version is the newest row (highest Id).</summary>
	public class BillingTermsVersion
	{
		public int Id { get; set; }
		/// <summary>The owning (selling) company.</summary>
		public int SellerCompanyId { get; set; }
		public string Title { get; set; } = default!;
		/// <summary>The version's own name, unique per seller, case-insensitively.</summary>
		public string Version { get; set; } = default!;
		/// <summary>What changed; only the seller sees it.</summary>
		public string? Note { get; set; }
		/// <summary><see cref="TermsSource"/>.</summary>
		public short SourceId { get; set; }
		/// <summary>Pasted text, with "\n" line ends.</summary>
		public string? Text { get; set; }
		/// <summary>The stored PDF, a name the server made.</summary>
		public string? FileName { get; set; }
		public long SizeBytes { get; set; }
		/// <summary>SHA-256 of the text's UTF-8 bytes or of the PDF's bytes, lower-case hex.</summary>
		public string Sha256 { get; set; } = default!;
		public int CreatedByUserId { get; set; }
		/// <summary>UTC.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The terms version a quote goes with. A company that is the buyer of such a quote may read the version.</summary>
	public class BillingDocumentTerms
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		public int TermsVersionId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class TermsSource
	{
		public const short Text = 1;
		public const short Pdf = 2;
	}

	public static class TermsLimits
	{
		public const int Title = 150;
		public const int Version = 30;
		public const int Note = 300;
		public const int FileName = 40;
		public const int Sha256 = 64;
		public const int MinText = 40;
		public const int MaxText = 200_000;
		public const int MaxPdfBytes = 10 * 1024 * 1024;
	}
}
