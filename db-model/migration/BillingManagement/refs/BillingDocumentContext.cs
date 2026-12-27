namespace db_model.BillingManagement
{
	/// <summary>Where a <see cref="BillingDocument"/> belongs. Platform: the Billing pages. Job: job quotes, seen by the Jobs area only.</summary>
	public class BillingDocumentContext
	{
		public const short Platform = 1;
		public const short Job = 2;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
