namespace db_model.CompanyManagement
{
	/// <summary>Text lengths and date bounds of <see cref="Link"/>, shared by the DTOs (api-server) and the column configuration (main-database).</summary>
	public static class LinkLimits
	{
		public const int Name = 100;
		public const int Url = 2000;
		public const int Description = 500;
		public const int RawSlack = 200;
		public static readonly DateOnly MinDate = new(1900, 1, 1);
		public static readonly DateOnly MaxDate = new(2199, 12, 31);
	}
}
