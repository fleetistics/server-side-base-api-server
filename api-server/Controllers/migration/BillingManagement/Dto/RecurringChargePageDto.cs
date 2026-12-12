namespace api_server.BillingManagement
{
	/// <summary>One page of the seller's recurring charges.</summary>
	public class RecurringChargePageDto
	{
		public required List<RecurringChargeRowDto> Items { get; set; }
		public required int TotalMatching { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
	}
}
