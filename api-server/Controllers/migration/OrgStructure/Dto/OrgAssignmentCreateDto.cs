using System.ComponentModel.DataAnnotations;
using db_model.OrgStructure;

namespace api_server.OrgStructure
{
	/// <summary>Gives a user a role at a unit of the caller's company.</summary>
	public class OrgAssignmentCreateDto
	{
		[Range(1, int.MaxValue)]
		public int UserId { get; set; }

		[Range(1, int.MaxValue)]
		public int OrgUnitId { get; set; }

		[Range(OrgRole.MinId, OrgRole.MaxId)]
		public short OrgRoleId { get; set; }

		/// <summary>Whether the role covers the levels below the unit. Not sent means true; stored as false on a Branch.</summary>
		public bool IsAppliedBelow { get; set; } = true;
	}
}
