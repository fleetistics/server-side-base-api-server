namespace db_model.CompanySettings
{
	/// <summary>The logo a company prints on its quotes, orders, invoices and statements; one per company, kept in the private file folder.</summary>
	public class CompanyDocumentLogo
	{
		public int CompanyId { get; set; }
		public required string FileName { get; set; }
		public required string ContentType { get; set; }
		public int Width { get; set; }
		public int Height { get; set; }
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
