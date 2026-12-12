namespace db_model.BillingManagement
{
	/// <summary>The claim of one charge for one month by one invoice. Unique (ChargeId, Month): a month of a charge is billed once, however many runs overlap.</summary>
	public class BillingRecurringChargeMonth
	{
		public int Id { get; set; }
		public int ChargeId { get; set; }
		/// <summary>First day of the month.</summary>
		public DateOnly Month { get; set; }
		public int InvoiceId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
