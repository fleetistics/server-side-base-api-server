namespace db_model.SalesManagement
{
	/// <summary>Link of an opportunity to a product of the seller's catalog. The display order is the Id.</summary>
	public class Opportunity2Product
	{
		public int Id { get; set; }
		public int OpportunityId { get; set; }
		public int ProductId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
