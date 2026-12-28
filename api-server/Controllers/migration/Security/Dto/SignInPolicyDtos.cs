namespace api_server.Security
{
	/// <summary>The sign-in rules of a company as the page edits them.</summary>
	public class SignInPolicyValuesDto
	{
		public required int MinLength { get; set; }
		public required bool RequireUpperAndLowerCase { get; set; }
		public required bool RequireNumber { get; set; }
		public required bool RequireSymbol { get; set; }
		/// <summary>Recent passwords that cannot be used again; 0 is off.</summary>
		public required int HistoryCount { get; set; }
		/// <summary>A code is required for portal sign-in.</summary>
		public required bool TwoFactorRequired { get; set; }
		public required int GracePeriodDays { get; set; }
		public required int RememberDeviceDays { get; set; }
	}

	public class SignInPolicySaveDto : SignInPolicyValuesDto
	{
		/// <summary>As loaded; null when the company had no settings of its own.</summary>
		public string? Version { get; set; }
	}

	public class SignInPolicyDto : SignInPolicyValuesDto
	{
		public string? Version { get; set; }
		public bool HasOwnSettings { get; set; }
		/// <summary>When the requirement was switched on; null while it is off.</summary>
		public DateTime? RequiredSince { get; set; }
		/// <summary>When the grace period ends or ended; null while the requirement is off.</summary>
		public DateTime? GraceEnds { get; set; }
		/// <summary>False when two-factor is off for this server.</summary>
		public bool ServerTwoFactorEnabled { get; set; }
		public bool CallerEmailConfirmed { get; set; }
		public string? CallerMaskedEmail { get; set; }
		public bool CallerHasOwnTwoFactor { get; set; }
		public int People { get; set; }
		/// <summary>People with a usable address and a confirmed one or their own two-factor.</summary>
		public int PeopleReady { get; set; }
		/// <summary>People with a usable address that is not confirmed and no two-factor of their own: the first code confirms it.</summary>
		public int PeopleToConfirm { get; set; }
		public int WithoutAddressCount { get; set; }
		/// <summary>At most 20 of the people without a usable address.</summary>
		public List<string> WithoutAddressNames { get; set; } = [];
	}

	public class SignInPersonDto
	{
		public int Id { get; set; }
		public string? Name { get; set; }
		public string? Email { get; set; }
		public string? Role { get; set; }
		/// <summary>noAddress, own, required, requiredFrom or off.</summary>
		public required string TwoFactor { get; set; }
		/// <summary>For requiredFrom.</summary>
		public DateTime? RequiredFrom { get; set; }
		public bool EmailConfirmed { get; set; }
		/// <summary>The latest sign-in to this company; null when there is none.</summary>
		public DateTime? LastSignIn { get; set; }
	}

	public class SignInPeoplePageDto
	{
		public List<SignInPersonDto> People { get; set; } = [];
		public int Total { get; set; }
		public int All { get; set; }
	}
}
