using db_model.OrgStructure;

namespace api_server.OrgStructure
{
	/// <summary>A role a user holds at an organization unit, with the user's name and e-mail. The company is not part of it (it is always the caller's).</summary>
	public class OrgAssignmentDto
	{
		public int Id { get; set; }
		public int UserId { get; set; }
		public string UserDisplayName { get; set; } = default!;
		/// <summary>Personal data: shown to the company's members on the Roles &amp; Admins page only.</summary>
		public string? UserEmail { get; set; }
		public int OrgUnitId { get; set; }
		/// <summary>An <see cref="OrgRole"/> id (1 to 10).</summary>
		public short OrgRoleId { get; set; }
		public bool IsAppliedBelow { get; set; }
		/// <summary>The user's main row in the company.</summary>
		public bool IsMain { get; set; }
		/// <summary>False when the user is no longer an active member of the company (the row is kept so an admin can remove it).</summary>
		public bool IsUserActive { get; set; }
	}
}
