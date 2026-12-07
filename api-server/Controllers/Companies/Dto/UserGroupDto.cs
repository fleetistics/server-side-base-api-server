using System.Diagnostics.CodeAnalysis;
using db_model.Companies;

namespace api_server.Companies
{
	public class UserGroupDto
	{
		public UserGroupDto() { }

		[SetsRequiredMembers]
		public UserGroupDto(UserGroup model)
		{
			Id = model.Id;
			Name = model.Name;
			CompanyId = model.CompanyId;
			GroupColor = model.GroupColor;
			Description = model.Description;
		}

		public required int Id { get; set; }
		public required string Name { get; set; }
		public required int CompanyId { get; set; }
		public required short GroupColor { get; set; }
		public string? Description { get; set; }
	}
}
