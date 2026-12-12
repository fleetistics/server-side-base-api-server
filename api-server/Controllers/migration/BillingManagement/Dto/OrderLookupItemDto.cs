namespace api_server.BillingManagement
{
	/// <summary>A reference row: payment terms, shipping methods, categories, pricing units.</summary>
	public class OrderLookupItemDto
	{
		public required short Id { get; set; }
		public required string Name { get; set; }
	}
}
