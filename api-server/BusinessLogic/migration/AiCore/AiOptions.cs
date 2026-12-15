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

		/// <summary>The AI Agent: credits, calculation defaults and the model call.</summary>
		public AiAgentOptions Agent { get; set; } = new();
	}

	/// <summary>Section <c>Ai:Agent</c>.</summary>
	public sealed class AiAgentOptions
	{
		/// <summary>Free credits a company gets each calendar month (UTC); unused ones do not carry over.</summary>
		public int FreeCreditsPerMonth { get; set; } = 1000;
		/// <summary>Credits one answer written by the model costs. An assumption from the prototype (about one dollar); a fallback answer is free. Set it from the measured model cost.</summary>
		public int CreditsPerQuestion { get; set; } = 50;
		/// <summary>Minutes after which a held (unfinished) question stops counting against the balance: its request died.</summary>
		public int HoldMinutes { get; set; } = 5;
		/// <summary>US dollars per US gallon when the company has not set its own price.</summary>
		public decimal DefaultFuelPricePerGallon { get; set; } = 3.75m;
		/// <summary>The share of the measured idle fuel that better habits can realistically save. An assumption, shown as one in the answer.</summary>
		public double IdleReductionShare { get; set; } = 0.3;
		/// <summary>Days of device readings behind the fuel figures.</summary>
		public int FuelPeriodDays { get; set; } = 30;
		/// <summary>A vehicle that has not reported for this many hours counts as offline.</summary>
		public int OfflineAfterHours { get; set; } = 24;
		/// <summary>A team member who has not signed in for this many days counts as inactive.</summary>
		public int InactiveAfterDays { get; set; } = 30;
		/// <summary>Seconds one model call may take.</summary>
		public int ModelTimeoutSeconds { get; set; } = 30;
		/// <summary>Model calls per question (2 = one retry after a bad reply).</summary>
		public int ModelAttempts { get; set; } = 2;
		public int MaxOutputTokens { get; set; } = 1200;
	}

	public sealed class AiMaskingOptions
	{
		/// <summary>The AI Agent sends the company's records, so it masks by default (decision of 14 Dec 2026).</summary>
		public bool Agent { get; set; } = true;
		/// <summary>Ask Bart sends only what the user typed. Off by default; before turning it on, the user's menu labels must be its never-mask list.</summary>
		public bool Bart { get; set; }
	}
}
