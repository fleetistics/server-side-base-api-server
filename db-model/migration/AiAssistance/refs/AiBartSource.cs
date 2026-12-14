namespace db_model.AiAssistance
{
	/// <summary>Where Bart's answer came from.</summary>
	public class AiBartSource
	{
		/// <summary>A staff correction ("verified by support"); no model call.</summary>
		public const short Verified = 1;
		/// <summary>The AI model.</summary>
		public const short Model = 2;
		/// <summary>Bart's built-in answers (topics, screen names, small talk), also used when the model is off or failed.</summary>
		public const short BuiltIn = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
