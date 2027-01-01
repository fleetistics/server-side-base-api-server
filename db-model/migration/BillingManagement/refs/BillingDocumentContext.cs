namespace db_model.BillingManagement
{
	/// <summary>Where a <see cref="BillingDocument"/> belongs. Platform: the Billing pages. Job: job quotes, seen by the Jobs area only, and job invoices, which the Billing invoice pages show and count too. Sales: Sales quotes, seen by the Sales area only, and Sales invoices, which the Billing invoice pages show and count too.</summary>
	public class BillingDocumentContext
	{
		public const short Platform = 1;
		public const short Job = 2;
		public const short Sales = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
