namespace db_model.AiAssistance
{
	/// <summary>Where an AI Agent question is in its life: the credits are held while it runs, charged when it ends.</summary>
	public class AiAgentRunStatus
	{
		/// <summary>Running: the credits are held and count against the balance. A hold older than <c>Ai:Agent:HoldMinutes</c> is ignored (the request died).</summary>
		public const short Held = 1;
		/// <summary>Finished: <see cref="AiAgentRun.Credits"/> is what was charged (0 for a free fallback answer).</summary>
		public const short Done = 2;
		/// <summary>The request failed before an answer: nothing is charged.</summary>
		public const short Released = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
