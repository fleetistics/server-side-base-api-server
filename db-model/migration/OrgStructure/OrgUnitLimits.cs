namespace db_model.OrgStructure
{
	/// <summary>Text limits of <see cref="OrgUnit"/>, shared by the DTOs (api-server) and the column lengths (main-database).</summary>
	public static class OrgUnitLimits
	{
		public const int Name = 100;
		public const int Code = 20;
		public const int Location = 150;
		public const int Street = 150;
		public const int City = 80;
		public const int State = 2;
		public const int Zip = 10;
	}
}
