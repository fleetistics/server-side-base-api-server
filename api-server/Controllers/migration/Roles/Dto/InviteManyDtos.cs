using System.ComponentModel.DataAnnotations;

namespace api_server.RoleGuards
{
	/// <summary>Invites several people with the same role, group, message, approval setting and validity.</summary>
	public class InviteManyDto
	{
		[Required, MinLength(1, ErrorMessage = "Enter at least one email address."), MaxLength(InviteManyLimit.PerSend, ErrorMessage = "At most 50 addresses can be invited at once.")]
		public required List<string> Emails { get; set; }

		public int? PermissionRoleId { get; set; }

		public int? GroupId { get; set; }

		[MaxLength(1000)]
		public string? Message { get; set; }

		public bool RequireAdminApproval { get; set; } = true;

		[AllowedValues(null, 1, 3, 7, 14, 30, ErrorMessage = "Choose 1, 3, 7, 14 or 30 days.")]
		public int? ValidDays { get; set; }
	}

	public static class InviteManyLimit
	{
		public const int PerSend = 50;
	}

	public class InviteManyItemDto
	{
		public required string Email { get; set; }
		/// <summary>"Invited", "InvalidEmail", "AlreadyMember", "Twice" or "Failed".</summary>
		public required string Result { get; set; }
		/// <summary>For an invited address: what happened to the email ("Sent", "NoTemplate", "NotAvailable" or "Failed").</summary>
		public string? EmailState { get; set; }
		/// <summary>For an invited address: the code, to pass on when the email did not go out.</summary>
		public string? JoinCode { get; set; }
	}

	public class InviteManyResultDto
	{
		public required List<InviteManyItemDto> Items { get; set; }
	}
}
