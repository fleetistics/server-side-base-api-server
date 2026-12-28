namespace db_model.BillingManagement
{
	/// <summary>The days before the first full month of a sales plan, billed. One row per charge; a void of the invoice removes it.</summary>
	public class BillingRecurringFirstDays
	{
		public int Id { get; set; }
		public int ChargeId { get; set; }
		public int InvoiceId { get; set; }
		public DateOnly FromDate { get; set; }
		public DateOnly ToDate { get; set; }
		public decimal Amount { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Months of a sales plan that are not billed because it was stopped: from <see cref="FromMonth"/> up to but not including <see cref="ToMonth"/>; no end while it is stopped.</summary>
	public class BillingRecurringPause
	{
		public int Id { get; set; }
		public int ChargeId { get; set; }
		public DateOnly FromMonth { get; set; }
		public DateOnly? ToMonth { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Where a seller's customers send a check or a bank transfer. Printed on invoices; never holds account numbers.</summary>
	public class BillingRemitTo
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		public string Payee { get; set; } = default!;
		public string Address { get; set; } = default!;
		public string? Phone { get; set; }
		public string? Email { get; set; }
		public string? Note { get; set; }
		public int UpdatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class RemitToLimits
	{
		public const int Payee = 120;
		public const int Address = 500;
		public const int Phone = 40;
		public const int Email = 254;
		public const int Note = 500;
	}
}
