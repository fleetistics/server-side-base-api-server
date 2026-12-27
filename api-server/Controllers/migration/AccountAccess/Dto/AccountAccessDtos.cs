namespace api_server.AccountAccess
{
	public sealed class AccountSessionDto
	{
		public int Id { get; set; }
		/// <summary>The person signed in.</summary>
		public required string Name { get; set; }
		public required string Device { get; set; }
		/// <summary>Null when not recorded.</summary>
		public string? ClientIp { get; set; }
		public DateTime SignedInDate { get; set; }
		public DateTime LastUsedDate { get; set; }
		public bool IsCurrent { get; set; }
		/// <summary>False for the session of the caller and for a device that signs in by itself.</summary>
		public bool CanSignOut { get; set; }
	}

	public sealed class AccountSessionPageDto
	{
		public required List<AccountSessionDto> Sessions { get; set; }
		/// <summary>Sessions that match the search.</summary>
		public int Total { get; set; }
		public int All { get; set; }
		/// <summary>Sessions of the whole company that "sign out all others" ends.</summary>
		public int OthersToSignOut { get; set; }
		public int OthersPeople { get; set; }
		/// <summary>How long an access token that is already out keeps working.</summary>
		public int AccessTokenMinutes { get; set; }
	}

	public sealed class SignOutOthersResultDto
	{
		public int SignedOut { get; set; }
	}
}
