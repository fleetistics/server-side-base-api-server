using System.Diagnostics.CodeAnalysis;
using db_model.UserManagement;

namespace api_server.Users
{
	public class UserLocationPrivacyDto
	{
		public UserLocationPrivacyDto() { }

		[SetsRequiredMembers]
		public UserLocationPrivacyDto(UserLocationPrivacy model)
		{
			UserId = model.UserId;
			PrivacyMode = model.PrivacyMode;
			LatestUpdate = model.LatestUpdate;
		}

		public required int UserId { get; set; }
		public required short PrivacyMode { get; set; }
		public required DateTime LatestUpdate { get; set; }
	}
}
