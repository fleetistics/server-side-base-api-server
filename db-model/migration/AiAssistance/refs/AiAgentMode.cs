namespace db_model.AiAssistance
{
	/// <summary>How an AI Agent answer was made.</summary>
	public class AiAgentMode
	{
		/// <summary>The model wrote the words around the calculated numbers. Charged.</summary>
		public const short Model = 1;
		/// <summary>The model failed or was off: the calculated facts are the answer. Free.</summary>
		public const short Fallback = 2;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
