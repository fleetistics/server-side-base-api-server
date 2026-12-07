using System.Diagnostics.CodeAnalysis;
using db_model.Companies;

namespace api_server.Companies
{
	public class UserJoinRequestDto
	{
		public UserJoinRequestDto() { }

		[SetsRequiredMembers]
		public UserJoinRequestDto(UserJoinRequest model)
		{
			Id = model.Id;
			CompanyId = model.CompanyId;
			UserJoinInvitationId = model.UserJoinInvitationId;
			UserId = model.UserId;
			StatusId = model.StatusId;
			CreationDate = model.CreationDate;
			HandledByCompanyUserId = model.HandledByCompanyUserId;
		}

		public required int Id { get; set; }
		public required int CompanyId { get; set; }
		public required int UserJoinInvitationId { get; set; }
		public required int UserId { get; set; }
		public required short StatusId { get; set; }
		public required DateTime CreationDate { get; set; }
		public required int HandledByCompanyUserId { get; set; }
	}
}
