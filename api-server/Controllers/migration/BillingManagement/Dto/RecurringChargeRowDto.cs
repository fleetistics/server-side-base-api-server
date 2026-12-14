namespace api_server.BillingManagement
{
	/// <summary>One recurring charge of the seller.</summary>
	public class RecurringChargeRowDto
	{
		public required int Id { get; set; }
		public required int BuyerCompanyId { get; set; }
		public required string BuyerName { get; set; }
		public required int OrderId { get; set; }
		public required string OrderNumber { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public required decimal Quantity { get; set; }
		public required string Unit { get; set; }
		public required string Period { get; set; }
		public required decimal Amount { get; set; }
		public required decimal MonthlyAmount { get; set; }
		public required DateOnly StartMonth { get; set; }
		public DateOnly? NextBill { get; set; }
		public required bool IsActive { get; set; }
		public DateOnly? StoppedFrom { get; set; }
	}
}
