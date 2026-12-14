namespace db_model.OrgStructure
{
	/// <summary>Text limits of <see cref="OrgUnit"/>, shared by the DTOs (api-server) and the column lengths (main-database).</summary>
	public static class OrgUnitLimits
	{
		public const int Name = 100;
		public const int Code = 20;
		public const int Location = 150;
	}
}
