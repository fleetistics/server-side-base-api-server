namespace api_server.BillingManagement
{
	/// <summary>This month's MRR of one product, or of all the others together.</summary>
	public class RevenueSliceDto
	{
		public int? ProductId { get; set; }
		public required string Name { get; set; }
		public required decimal Amount { get; set; }
		public required bool IsOther { get; set; }
	}
}
