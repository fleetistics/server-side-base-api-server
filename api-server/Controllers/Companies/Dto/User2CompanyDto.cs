using System.Diagnostics.CodeAnalysis;
using db_model.Companies;

namespace api_server.Companies
{
	public class User2CompanyDto
	{
		public User2CompanyDto() { }

		[SetsRequiredMembers]
		public User2CompanyDto(User2Company model)
		{
			CompanyId = model.CompanyId;
			UserId = model.UserId;
			PermissionRoleId = model.PermissionRoleId;
			StatusId = model.StatusId;
			JoinTypeId = model.JoinTypeId;
			JoinedDate = model.JoinedDate;
		}

		public required int CompanyId { get; set; }
		public required int UserId { get; set; }
		public required int PermissionRoleId { get; set; }
		public required short StatusId { get; set; }
		public required short JoinTypeId { get; set; }
		public required DateTime JoinedDate { get; set; }
	}
}
