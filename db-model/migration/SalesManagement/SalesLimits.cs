namespace db_model.SalesManagement
{
	/// <summary>Text lengths, counts and ranges of the sales pipeline and opportunities, shared by the DTOs (api-server) and the column configuration (main-database).</summary>
	public static class SalesLimits
	{
		public const int Name = 200;
		public const int Notes = 2000;
		public const int RefName = 30;
		public const decimal MaxMoney = 1_000_000_000.00m;
		public const int MaxProducts = 20;
		public const int MaxSearch = 100;
		public const int MaxPageSizeBoard = 500;
		public const int MaxPageSizeOpp = 100;
		public const int DefaultPageSize = 25;
		public const int PickerDefault = 20;
		public const int PickerMax = 50;
		public const int RawSlack = 200;
	}
}
