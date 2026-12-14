namespace db_model.AiAssistance
{
	/// <summary>Column sizes of <see cref="AiBartEntry"/>, shared by the configuration and the service that cuts texts to fit.</summary>
	public static class AiBartEntryLimits
	{
		public const int ConversationId = 40;
		public const int Query = 2000;
		public const int Response = 4000;
		public const int ScreenPath = 300;
		public const int TargetLabel = 100;
		public const int TopicId = 40;
		public const int Correction = 4000;
	}
}
