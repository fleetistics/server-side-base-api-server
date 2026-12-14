namespace db_model.BillingManagement
{
	/// <summary>The last number handed out for one seller, document type and year. Written only by the number service's raw upsert, never loaded by EF.</summary>
	public class DocumentCounter
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		public short DocumentTypeId { get; set; }
		public int Year { get; set; }
		public int LastNumber { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
