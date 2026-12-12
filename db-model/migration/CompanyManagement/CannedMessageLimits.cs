namespace db_model.CompanyManagement
{
	/// <summary>Text limits of <see cref="CannedMessage"/>, shared by the DTOs (api-server) and the column lengths (main-database).</summary>
	public static class CannedMessageLimits
	{
		public const int Title = 60;
		public const int Message = 300;
		/// <summary>Extra characters a request may carry before trimming; longer raw input is refused.</summary>
		public const int RawSlack = 200;
	}
}
