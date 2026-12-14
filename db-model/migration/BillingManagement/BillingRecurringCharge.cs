namespace db_model.BillingManagement
{
	/// <summary>One recurring line of a completed order, billed once a month by the recurring run until it is stopped. MRR of a buyer is the sum of its active charges.</summary>
	public class BillingRecurringCharge
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		public int BuyerCompanyId { get; set; }
		public int? BuyerContactUserId { get; set; }
		public int OrderId { get; set; }
		/// <summary>The order line it came from. Unique: one charge per line.</summary>
		public int OrderLineId { get; set; }
		public int? ProductId { get; set; }
		public string Sku { get; set; } = default!;
		public string Name { get; set; } = default!;
		public decimal Quantity { get; set; }
		public string Unit { get; set; } = default!;
		/// <summary>MonthlyOf the line (a yearly unit divides by 12), fixed when the charge is made.</summary>
		public decimal MonthlyAmount { get; set; }
		/// <summary>First day of the first month billed.</summary>
		public DateOnly StartMonth { get; set; }
		/// <summary>First day of the first month NOT billed; null = active.</summary>
		public DateOnly? StoppedFrom { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
