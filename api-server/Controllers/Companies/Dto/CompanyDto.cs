using System.Diagnostics.CodeAnalysis;
using db_model.Companies;

namespace api_server.Companies
{
	public class CompanyDto
	{
		public CompanyDto() { }

		[SetsRequiredMembers]
		public CompanyDto(Company model)
		{
			Id = model.Id;
			Name = model.Name;
			StatusId = model.StatusId;
		}

		public required int Id { get; set; }
		public required string Name { get; set; }
		public required short StatusId { get; set; }
	}
}
