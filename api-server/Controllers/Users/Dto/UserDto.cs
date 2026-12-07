using System.Diagnostics.CodeAnalysis;

using db_model.UserManagement;
using api_server.Medias;

namespace api_server.Users
{
	public class UserDto 
	{
		public UserDto() { }

		[SetsRequiredMembers]
		public UserDto(User user)
		{
			Id = user.Id;
            CompanyId = user.CompanyId;
            DisplayName = user.DisplayName;
			UserName = user.UserName;
			//StatusId = user.StatusId;
			FirstName = user.FirstName;
			LastName = user.LastName;
			KindId = user.KindId;
			Phone = user.Phone;
			Email = user.Email;
			IsMfaEnabled = user.IsMfaEnabled;
			IsEmailVerified = user.IsEmailVerified;
			IsPhoneVerified = user.IsPhoneVerified;
            IconKeyOnMap = user.IconKeyOnMap;
			if (user.AvatarImage != null)
			{
                AvatarImage = new UploadedMediaDto(user.AvatarImage);
			}
			if (user.GovIDImage != null)
			{
                GovIDImage = new UploadedMediaDto(user.GovIDImage);
			}
		}

		public required int Id { get; set; }
        public int? CompanyId { get; set; }
        public required string DisplayName { get; set; }
		public required string UserName { get; set; }
		//public short StatusId { get; set; }
		public required string FirstName { get; set; }
		public string? LastName { get; set; }
		/// <summary>What the user is: 1 User, 2 Contact, 3 Test (read only).</summary>
		public required short KindId { get; set; }
        public short? IconKeyOnMap { get; set; }
        public string? Phone { get; set; }
		public string? Email { get; set; }
		public bool? IsMfaEnabled { get; set; }
		public bool? IsEmailVerified { get; set; }
		public bool? IsPhoneVerified { get; set; }
        public UploadedMediaDto? AvatarImage { get; set; }
        public UploadedMediaDto? GovIDImage { get; set; }
    }
}
