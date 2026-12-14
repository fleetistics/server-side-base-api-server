namespace db_model.AiAssistance
{
	/// <summary>Text limits of <see cref="AiRequest"/>, shared by the DTOs (api-server) and the DB configuration (main-database).</summary>
	public static class AiRequestLimits
	{
		public const int Question = 2000;
		public const int ErrorCode = 40;
		public const int Model = 100;
		public const int Provider = 60;
		public const int PromptVersion = 40;
	}
}
