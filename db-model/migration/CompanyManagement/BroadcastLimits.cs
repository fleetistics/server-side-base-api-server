namespace db_model.CompanyManagement
{
	/// <summary>Limits of <see cref="Broadcast"/>, shared by the DTO (api-server) and the column length (main-database).</summary>
	public static class BroadcastLimits
	{
		public const int Message = 300;
		public const int RawSlack = 200;
		/// <summary>How many broadcasts the history returns.</summary>
		public const int MaxRows = 100;
	}
}
