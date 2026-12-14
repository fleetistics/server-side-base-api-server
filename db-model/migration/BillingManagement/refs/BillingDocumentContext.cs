namespace db_model.BillingManagement
{
	/// <summary>Where a <see cref="BillingDocument"/> belongs. Platform now; Job is added with item 22.</summary>
	public class BillingDocumentContext
	{
		public const short Platform = 1;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
