namespace api_server.OrgStructure
{
	/// <summary>An active member of the caller's company who can be given a role (GET /api/org/members).</summary>
	public class OrgMemberDto
	{
		public int UserId { get; set; }
		public string DisplayName { get; set; } = default!;
		/// <summary>Personal data.</summary>
		public string? Email { get; set; }
	}
}
