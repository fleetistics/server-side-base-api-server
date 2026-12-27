namespace api_server.Security
{
	public sealed class SecurityOverviewDto
	{
		/// <summary>Active members of the company whose user is active.</summary>
		public int People { get; set; }
		public int WithTwoFactor { get; set; }
		/// <summary>False: the server ignores the two-factor setting of each person.</summary>
		public bool TwoFactorEnabled { get; set; }
		public int ActiveSessions { get; set; }
		public int WrongCodes24h { get; set; }
	}

	public sealed class SecurityPersonDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
	}

	public sealed class SecurityPeoplePageDto
	{
		public required List<SecurityPersonDto> People { get; set; }
		/// <summary>People who match the search.</summary>
		public int Total { get; set; }
		/// <summary>People without two-factor, whatever the search.</summary>
		public int All { get; set; }
	}
}
