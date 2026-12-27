namespace db_model.FleetManagement
{
	public static class ServiceTimeUnit
	{
		public const short Days = 1;
		public const short Months = 2;
		public const short Max = Months;
	}

	public static class ServiceScheduleLimits
	{
		public const int Task = 200;
		public const int FirstNumber = 1;
		public const int MaxDays = 3650;
		public const int MaxMonths = 120;
		public const int PageSize = 100;
	}
}
