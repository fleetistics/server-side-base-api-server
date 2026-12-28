namespace api_server.CompanyModules
{
	public sealed class CompanyModuleDto
	{
		public required string Key { get; set; }
		public bool IsOn { get; set; }
		/// <summary>Of the last change; absent when the module was never switched.</summary>
		public DateTime? ChangedDate { get; set; }
		public string? ChangedByName { get; set; }
	}

	public sealed class CompanyModulesDto
	{
		public required List<CompanyModuleDto> Modules { get; set; }
		/// <summary>The caller's own menu always shows everything.</summary>
		public bool SeesFullMenu { get; set; }
	}

	public sealed class CompanyModuleSaveDto
	{
		public bool? IsOn { get; set; }
	}

	public sealed class CompanyModuleChangeDto
	{
		public int Id { get; set; }
		public required string Key { get; set; }
		public bool IsOn { get; set; }
		public DateTime ChangedDate { get; set; }
		public string? ChangedByName { get; set; }
	}

	public sealed class CompanyModuleHistoryDto
	{
		public required List<CompanyModuleChangeDto> Items { get; set; }
		public int Total { get; set; }
		public int PageSize { get; set; }
	}
}
