namespace api_server.BillingManagement
{
	/// <summary>Query of the buyer's quotes, orders, statement and subscription. SellerCompanyId narrows to one seller; for the statement and subscription it picks the seller (default the oldest book row).</summary>
	public class PurchaseSellerQuery
	{
		public int? SellerCompanyId { get; set; }
	}
}
