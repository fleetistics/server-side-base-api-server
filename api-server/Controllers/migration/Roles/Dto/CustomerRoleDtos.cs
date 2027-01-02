namespace api_server.RoleGuards
{
	public class CustomerRoleDto
	{
		public required int Id { get; set; }

		public required int CompanyId { get; set; }

		public required string CompanyName { get; set; }

		public required string Name { get; set; }

		public string? Description { get; set; }

		/// <summary>Memberships with the role, removed ones left out.</summary>
		public required int UserCount { get; set; }
	}

	public class CustomerRoleListDto
	{
		public required List<CustomerRoleDto> Items { get; set; }

		public required int TotalMatching { get; set; }

		public required int Page { get; set; }

		public required int PageSize { get; set; }
	}

	public class CustomerRoleQueryDto
	{
		/// <summary>Found in the company name, the role name or the description.</summary>
		public string? Search { get; set; }

		/// <summary>company (default), role or users.</summary>
		public string? Sort { get; set; }

		public bool Descending { get; set; }

		public int Page { get; set; } = 1;
	}
}
