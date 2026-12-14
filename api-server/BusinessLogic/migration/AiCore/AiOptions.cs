namespace api_server.AiCore
{
	/// <summary>Configuration section <c>Ai</c> (the model itself is <c>Ai:Model</c>, see <see cref="AiModelSettings"/>).</summary>
	public sealed class AiOptions
	{
		public const string SectionName = "Ai";

		/// <summary>
		/// The Fleetistics staff company: its active members are staff (they write Ask Bart's corrections and read the AI Query Log of every company).
		/// Null = nobody is staff, so the staff screens answer 403 until it is set.
		/// </summary>
		public int? StaffCompanyId { get; set; }

		/// <summary>
		/// The system role (one with no company) whose members administer the AI Agent of their company: edit and create skills, change its settings, buy
		/// credits. A company's own role with the same name does not count. Compared case-insensitively, like Join:CompanyCodeRole.
		/// </summary>
		public string AdminRoleName { get; set; } = "Administrator";

		/// <summary>Days <c>ai_request</c> rows are kept; 0 = keep them all (the log is the material for improving the answers).</summary>
		public int LogRetentionDays { get; set; }

		/// <summary>Whether names are masked before text goes to the model vendor, per assistant.</summary>
		public AiMaskingOptions MaskEntities { get; set; } = new();
	}

	public sealed class AiMaskingOptions
	{
		/// <summary>The AI Agent sends the company's records, so it masks by default (decision of 14 Dec 2026).</summary>
		public bool Agent { get; set; } = true;
		/// <summary>Ask Bart sends only what the user typed. Off by default; before turning it on, the user's menu labels must be its never-mask list.</summary>
		public bool Bart { get; set; }
	}
}
