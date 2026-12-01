using db_model.UserManagement;

namespace api_server.Users
{
	public class UserLocationPrivacyDto
	{
		public UserLocationPrivacyDto() { }

		public UserLocationPrivacyDto(UserLocationPrivacy model)
		{
			UserId = model.UserId;
			PrivacyMode = model.PrivacyMode;
			LatestUpdate = model.LatestUpdate;
		}

		public int UserId { get; set; }
		public short PrivacyMode { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
