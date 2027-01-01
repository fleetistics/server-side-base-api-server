namespace db_model.SalesManagement
{
	/// <summary>The Sales part of a billing document of context Sales: one row for each Sales quote and each Sales invoice.</summary>
	public class SalesDocumentInfo
	{
		public int DocumentId { get; set; }
		/// <summary>An active member of the seller who sees the customer.</summary>
		public int OwnerUserId { get; set; }
		public int? OpportunityId { get; set; }
		/// <summary>The accepted quote an invoice was made from. Only the invoice that Accept made has it.</summary>
		public int? QuoteId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
