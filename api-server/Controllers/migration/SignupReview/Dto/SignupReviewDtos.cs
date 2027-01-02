namespace api_server.SignupReview
{
	public class SignupQuery
	{
		/// <summary>open (default), approved, blocked or all.</summary>
		public string? Status { get; set; }
		public string? Search { get; set; }
		public int Page { get; set; } = 1;
	}

	public class SignupRowDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
		public string? EmailDomain { get; set; }
		public string? Phone { get; set; }
		public List<string> Companies { get; set; } = [];
		/// <summary>Null when the person has not signed in yet.</summary>
		public DateTime? FirstSignIn { get; set; }
		/// <summary>competitor, free-email, duplicate-phone.</summary>
		public List<string> Flags { get; set; } = [];
		/// <summary>pending, approved or blocked.</summary>
		public string Status { get; set; } = default!;
		/// <summary>Blocked here, but the account was changed elsewhere since.</summary>
		public bool ChangedElsewhere { get; set; }
		public bool CanApprove { get; set; }
		public bool CanBlock { get; set; }
		public bool CanUnblock { get; set; }
	}

	public class SignupListDto
	{
		public List<SignupRowDto> Items { get; set; } = [];
		public int TotalMatching { get; set; }
		public int PageSize { get; set; }
		/// <summary>All entries, whatever the filter.</summary>
		public int Total { get; set; }
		public int Awaiting { get; set; }
		public int Flagged { get; set; }
		public int Approved { get; set; }
		public int Blocked { get; set; }
		/// <summary>Registrations after this day are listed.</summary>
		public DateTime? StartDate { get; set; }
		public int AccessTokenMinutes { get; set; }
	}

	public class SignupEventDto
	{
		/// <summary>approved, blocked, unblocked, note or sessions-ended.</summary>
		public string Kind { get; set; } = default!;
		public string? Text { get; set; }
		public string ByName { get; set; } = default!;
		public DateTime At { get; set; }
	}

	public class SignupDetailDto
	{
		/// <summary>The company is in your account list and may not yet pay by purchase order.</summary>
		public bool CanAllowPurchaseOrders { get; set; }
		public SignupRowDto Entry { get; set; } = default!;
		public string? Email { get; set; }
		public string? Reason { get; set; }
		public string? DecidedByName { get; set; }
		public DateTime? DecidedAt { get; set; }
		/// <summary>Newest first.</summary>
		public List<SignupEventDto> History { get; set; } = [];
		public int OpenSessions { get; set; }
		/// <summary>Open sessions without a key: they cannot be ended.</summary>
		public int UnendableSessions { get; set; }
		public bool CanEndSessions { get; set; }
		public int AccessTokenMinutes { get; set; }
	}

	public class SignupReasonDto
	{
		public string? Reason { get; set; }
	}

	public class SignupNoteDto
	{
		public string? Text { get; set; }
	}

	public class SignupSettingsDto
	{
		public List<string> Domains { get; set; } = [];
		public List<string> FreeEmailDomains { get; set; } = [];
		public DateTime? StartDate { get; set; }
	}

	public class SignupDomainDto
	{
		public string? Domain { get; set; }
	}
}
