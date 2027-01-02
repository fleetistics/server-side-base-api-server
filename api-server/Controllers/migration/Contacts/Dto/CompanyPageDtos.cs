namespace api_server.Controllers.migration.Contacts.Dto
{
	/// <summary>The filters of the Companies page. The caller's own company is never in it.</summary>
	public class CompanyFilterQuery
	{
		/// <summary>In the name, industry, city, account number and the names of the visible, not archived contacts.</summary>
		public string? Search { get; set; }
		/// <summary>A CompanyType id.</summary>
		public short? Type { get; set; }
		/// <summary>1 Active, 13 Suspended, 14 Archived.</summary>
		public short? Status { get; set; }
		/// <summary>lt10 (under $10M), 10to25 or gt25 ($25M and more). A company without a revenue is in none.</summary>
		public string? Revenue { get; set; }
		/// <summary>With State: one of the places of the filter options.</summary>
		public string? City { get; set; }
		public string? State { get; set; }
	}

	/// <summary>The filters and the order of the table and of the export.</summary>
	public class CompanySortQuery : CompanyFilterQuery
	{
		/// <summary>name (default), contact, city, vehicles, employees, revenue or status. Empty values come last.</summary>
		public string? Sort { get; set; }
		public bool Descending { get; set; }
	}

	public class CompanyPageQuery : CompanySortQuery
	{
		/// <summary>From 1.</summary>
		public int Page { get; set; } = 1;
		/// <summary>25 (default), 50 or 100.</summary>
		public int PageSize { get; set; } = 25;
	}

	public class CompanyPageRowDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
		public required short TypeId { get; set; }
		public string? Industry { get; set; }
		public string? AccountNumber { get; set; }
		public required short StatusId { get; set; }
		/// <summary>City and state of the first job site.</summary>
		public string? City { get; set; }
		public string? State { get; set; }
		public int? FleetVehicles { get; set; }
		public int? Employees { get; set; }
		public decimal? AnnualRevenue { get; set; }
		/// <summary>The stored primary contact, else the first active person the caller can see.</summary>
		public int? ContactUserId { get; set; }
		public string? ContactName { get; set; }
		public string? ContactTitle { get; set; }
		public string? ContactEmail { get; set; }
		public required bool IsPrivate { get; set; }
	}

	public class CompanyPageDto
	{
		public required List<CompanyPageRowDto> Items { get; set; }
		/// <summary>How many the filters match, on all pages.</summary>
		public required int Total { get; set; }
	}

	public class CompanySummaryDto
	{
		/// <summary>All companies the caller sees, and the active ones among them (no filter).</summary>
		public required int All { get; set; }
		public required int Active { get; set; }
		/// <summary>What the filters match, on all pages, with its vehicles and revenue.</summary>
		public required int Matching { get; set; }
		public required long Vehicles { get; set; }
		public required decimal Revenue { get; set; }
	}

	public class CompanyPlaceDto
	{
		public string? City { get; set; }
		public string? State { get; set; }
	}

	public class CompanyFilterOptionsDto
	{
		public required List<CompanyPlaceDto> Places { get; set; }
	}

	public class CompanyExportDto
	{
		public required List<CompanyPageRowDto> Items { get; set; }
		/// <summary>True when the filters match more than were returned (10,000).</summary>
		public required bool HasMore { get; set; }
	}
}
