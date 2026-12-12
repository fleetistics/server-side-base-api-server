namespace api_server.BillingManagement
{
	/// <summary>A recurring charge of the buyer. Period: month or year.</summary>
	public class PurchaseChargeDto
	{
		public required int Id { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public required decimal Quantity { get; set; }
		public required string Unit { get; set; }
		public required decimal UnitPrice { get; set; }
		public required string Period { get; set; }
		public required decimal Amount { get; set; }
		public required decimal MonthlyAmount { get; set; }
		public required DateOnly StartMonth { get; set; }
		public DateOnly? NextBill { get; set; }
		public required bool IsActive { get; set; }
		public DateOnly? StoppedFrom { get; set; }
	}
}
