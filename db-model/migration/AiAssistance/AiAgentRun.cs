namespace db_model.AiAssistance
{
	/// <summary>
	/// One question asked of the AI Agent and what it cost. This table IS the credit ledger: a company's free credits of a month are the monthly allowance
	/// (<c>Ai:Agent:FreeCreditsPerMonth</c>) minus the credits of its rows of that month that are Held (and not stale) or Done. Nothing carries over;
	/// purchased credits come later as a second source of credits.
	/// <para>The question itself and the model figures are in <c>ai_request</c> (<see cref="AiRequestId"/>); this row keeps the money side and the answer shown to the user.</para>
	/// <para>Volume: a company asks a few questions a day at most (each costs credits). Retention follows <c>Ai:LogRetentionDays</c>, like <c>ai_request</c>.</para>
	/// </summary>
	public class AiAgentRun
	{
		public long Id { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		/// <summary>UTC. The month of the free allowance is taken from it.</summary>
		public DateTime CreationDate { get; set; }
		/// <summary><see cref="AiAgentRunStatus"/>.</summary>
		public short StatusId { get; set; }
		/// <summary><see cref="AiAgentMode"/>; null while the question is Held, and for a Released one.</summary>
		public short? ModeId { get; set; }
		/// <summary>Credits held (Held) or charged (Done: 0 for a fallback answer); 0 for a Released row.</summary>
		public int Credits { get; set; }
		/// <summary>A default question's title ("Fleet") or the start of the typed question.</summary>
		public string Label { get; set; } = default!;
		/// <summary>The ids of the skills used, comma separated.</summary>
		public string SkillKeys { get; set; } = default!;
		/// <summary>The answer shown to the user, as JSON, with the real (unmasked) names. Null until the question is Done. Personal data: only the company's own users and staff see it.</summary>
		public string? AnswerJson { get; set; }
		/// <summary>The organization units its content was made with; null for the whole company.</summary>
		public int[]? ReachUnitIds { get; set; }
		/// <summary>The shared request log row (the question as typed, tokens, time); null for a Released row.</summary>
		public long? AiRequestId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
