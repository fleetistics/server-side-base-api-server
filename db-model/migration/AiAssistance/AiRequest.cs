namespace db_model.AiAssistance
{
	/// <summary>
	/// One question asked of an AI assistant (or one action in its chat), with how it was answered and what the model call cost. Shared by every assistant
	/// (<see cref="AssistantId"/>); each assistant keeps what is its own (Bart's rating and correction, the Agent's credits) in its own tables that point here.
	/// <para>
	/// High-volume log: about one row per question (a busy company: tens a day). Retention: <c>Ai:LogRetentionDays</c>, 0 = keep (the log is the material
	/// for improving the answers; 90 days is the suggestion once it has been analysed); the cleanup service comes with the first assistant and deletes by
	/// <see cref="CreationDate"/> through the <c>CreationDate</c> index. No partitioning needed at this volume.
	/// </para>
	/// </summary>
	public class AiRequest
	{
		/// <summary>Append-only log: long id.</summary>
		public long Id { get; set; }
		/// <summary><see cref="AiAssistant"/>.</summary>
		public short AssistantId { get; set; }
		/// <summary>The company the question is about (the caller's current company). Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>Who asked: the signed-in user.</summary>
		public int UserId { get; set; }
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		/// <summary>
		/// The question as the user typed it, NOT masked (masking applies only to what is sent to the model vendor). Personal data: it may name people
		/// and vehicles; shown only to the asker and to staff, never logged elsewhere.
		/// </summary>
		public string Question { get; set; } = default!;
		/// <summary><see cref="AiRequestOutcome"/>.</summary>
		public short OutcomeId { get; set; }
		/// <summary>Why the model was not used, when <see cref="OutcomeId"/> is Fallback or Failed: a short stable key (timeout, not_configured, unreachable, refused, bad_reply ...). Never exception text.</summary>
		public string? ErrorCode { get; set; }
		/// <summary>The model id the endpoint reported (or the one configured); null when no model was called.</summary>
		public string? Model { get; set; }
		/// <summary>The upstream provider when the endpoint names it (OpenRouter); null otherwise.</summary>
		public string? Provider { get; set; }
		/// <summary>The assistant's prompt version, so a change in answer quality can be tied to a prompt change.</summary>
		public string? PromptVersion { get; set; }
		/// <summary>Model calls made for this request (0 = none; 2 = one retry).</summary>
		public short ModelCalls { get; set; }
		/// <summary>Input tokens over all model calls.</summary>
		public int InputTokens { get; set; }
		/// <summary>Output tokens over all model calls (reasoning included).</summary>
		public int OutputTokens { get; set; }
		/// <summary>Wall time of the whole request on the server, in milliseconds.</summary>
		public int ElapsedMs { get; set; }
		/// <summary>How many names were replaced with placeholders before the model call; null = masking was off for this request.</summary>
		public int? MaskCount { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
