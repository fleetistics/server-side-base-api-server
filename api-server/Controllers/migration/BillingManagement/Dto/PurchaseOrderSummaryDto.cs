namespace api_server.BillingManagement
{
	/// <summary>Counts and spend over the listed orders.</summary>
	public class PurchaseOrderSummaryDto
	{
		public required int Open { get; set; }
		public required int Completed { get; set; }
		public required decimal SpendYtd { get; set; }
	}
}
