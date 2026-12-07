using System.Diagnostics.CodeAnalysis;
using db_model.Companies;

namespace api_server.Companies
{
	public class PermissionRoleDto
	{
		public PermissionRoleDto() { }

		[SetsRequiredMembers]
		public PermissionRoleDto(PermissionRole model)
		{
			Id = model.Id;
			Name = model.Name;
			CompanyId = model.CompanyId;
			IsDefault = model.IsDefault;
			Description = model.Description;
		}

		public required int Id { get; set; }
		public required string Name { get; set; }
		public int? CompanyId { get; set; }
		public bool? IsDefault { get; set; }
		public string? Description { get; set; }
	}
}
