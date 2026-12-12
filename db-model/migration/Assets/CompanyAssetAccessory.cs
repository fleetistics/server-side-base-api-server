namespace db_model.Assets
{
	/// <summary>
	/// An accessory name on one asset. A name stays here when it is removed from the company's catalog. The company is the asset's (reached through
	/// <see cref="AssetId"/>), so there is no CompanyId. The name is unique per asset, case-insensitively.
	/// </summary>
	public class CompanyAssetAccessory
	{
		public int Id { get; set; }
		public int AssetId { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
