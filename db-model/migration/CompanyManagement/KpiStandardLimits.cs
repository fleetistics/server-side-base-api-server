namespace db_model.CompanyManagement
{
	/// <summary>Limits of <see cref="KpiStandard"/>, shared by the DTOs (api-server) and the column configuration (main-database).</summary>
	public static class KpiStandardLimits
	{
		public const int KpiKey = 30;
		public const int Unit = 20;
		/// <summary>Largest stored target number (inclusive); the smallest is 0.</summary>
		public const double MaxNumber = 1_000_000_000;
	}
}
