using System.Diagnostics.CodeAnalysis;
using db_model.Companies;

namespace api_server.Companies
{
	public class User2GroupDto
	{
		public User2GroupDto() { }

		[SetsRequiredMembers]
		public User2GroupDto(User2Group model)
		{
			CompanyId = model.CompanyId;
			UserId = model.UserId;
			GroupId = model.GroupId;
		}

		public required int CompanyId { get; set; }
		public required int UserId { get; set; }
		public required int GroupId { get; set; }
	}
}
