namespace db_model.OrgStructure
{
	/// <summary>Limits of <see cref="OrgTransfer"/>, shared by the DTOs (api-server) and the column lengths (main-database).</summary>
	public static class OrgTransferLimits
	{
		public const int Reason = 200;
		/// <summary>The latest return-by date a loan may have (the same bound as the asset dates).</summary>
		public static readonly DateOnly MaxUntil = new(2199, 12, 31);
	}
}
