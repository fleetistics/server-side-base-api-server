namespace db_model.FleetManagement
{
	/// <summary>
	/// The group an asset is in; an asset is in at most one. There is no CompanyId: the row is always reached through its group, whose company it is
	/// (the service only links a group and an asset of the same company).
	/// </summary>
	public class FleetGroup2CompanyAsset
	{
		public int Id { get; set; }
		public int FleetGroupId { get; set; }
		public int CompanyAssetId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
