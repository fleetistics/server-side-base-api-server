namespace api_server.BillingManagement
{
	public class RecurringChargeDto
	{
		public required int Id { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public required decimal Quantity { get; set; }
		public required string Unit { get; set; }
		public required decimal MonthlyAmount { get; set; }
		public required DateOnly StartMonth { get; set; }
		/// <summary>First day of the first month not billed; null = active.</summary>
		public DateOnly? StoppedFrom { get; set; }
		public required bool IsActive { get; set; }
		public DateOnly? LastBilledMonth { get; set; }
	}
}
