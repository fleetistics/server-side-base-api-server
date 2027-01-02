namespace db_model.AiAssistance
{
	/// <summary>
	/// One row of Ask Bart's chat log: a question and Bart's answer, or an action in the chat. Staff read it in the AI Query Log, rate-check it and attach a
	/// <b>correction</b> (a better answer); corrections that are switched on become Bart's verified answers. The model call behind an answer is in <see cref="AiRequestId"/>.
	/// <para>
	/// High-volume log (about one row per question, like <c>ai_request</c>). Retention: <c>Ai:LogRetentionDays</c> (0 = keep). A row that carries a correction is
	/// Bart's training data and is never deleted by the cleanup, whatever its age (it only loses its question text when the user is anonymised, which is a separate step).
	/// </para>
	/// </summary>
	public class AiBartEntry
	{
		public long Id { get; set; }
		/// <summary>The caller's current company when they asked.</summary>
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		/// <summary>The chat window's conversation (a client-made key, unique enough per user; never trusted for access: every read checks the user or staff).</summary>
		public string ConversationId { get; set; } = default!;
		public DateTime CreationDate { get; set; }
		/// <summary><see cref="AiBartEntryKind"/>.</summary>
		public short KindId { get; set; }
		/// <summary>What the user typed (personal data, not masked); for an action, a short label such as "Request a Call Back".</summary>
		public string Query { get; set; } = default!;
		public string Response { get; set; } = default!;
		/// <summary><see cref="AiBartSource"/>.</summary>
		public short SourceId { get; set; }
		/// <summary><see cref="AiBartRating"/>; null = not rated.</summary>
		public short? RatingId { get; set; }
		/// <summary>The menu path of the screen the answer points at (for example "Admin › User Management"); null when none. Menus are per company, so this is text, not an id.</summary>
		public string? ScreenPath { get; set; }
		/// <summary>The label of the control to point at on that screen (used by the live capture); null when none.</summary>
		public string? TargetLabel { get; set; }
		/// <summary>The built-in topic that answered, when <see cref="SourceId"/> is BuiltIn and a topic matched.</summary>
		public string? TopicId { get; set; }
		/// <summary>The shared request log row for this answer (model, tokens, time); null for actions.</summary>
		public long? AiRequestId { get; set; }

		/// <summary>Staff's better answer; null = no correction. Used as a verified answer while <see cref="CorrectionTrain"/> is true.</summary>
		public string? CorrectionText { get; set; }
		public int? CorrectionByUserId { get; set; }
		public DateTime? CorrectionDate { get; set; }
		/// <summary>"Add to Bart's training data": false keeps the correction on the entry but Bart does not use it.</summary>
		public bool CorrectionTrain { get; set; } = true;
		/// <summary>The correction applies only to this company; null = every company (the default).</summary>
		public int? CorrectionCompanyId { get; set; }

		/// <summary>The support case that was opened from this entry; null = none.</summary>
		public int? SupportCaseId { get; set; }

		public DateTime LatestUpdate { get; set; }
	}
}
