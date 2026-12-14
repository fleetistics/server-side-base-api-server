namespace db_model.BillingManagement
{
	/// <summary>What a <see cref="PriceTier"/> quantity counts.</summary>
	public class PricingUnit
	{
		public const short Users = 1;
		public const short Assets = 2;
		public const short Items = 3;
		public const short Other = 4;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
