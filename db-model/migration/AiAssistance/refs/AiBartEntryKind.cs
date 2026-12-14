namespace db_model.AiAssistance
{
	/// <summary>What one row of Bart's chat log is.</summary>
	public class AiBartEntryKind
	{
		/// <summary>A question the user asked and Bart's answer.</summary>
		public const short Question = 1;
		/// <summary>Something that is not a question: an escalation button (support case, call-back, call, message to the account manager) or a staff reply.</summary>
		public const short Action = 2;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
