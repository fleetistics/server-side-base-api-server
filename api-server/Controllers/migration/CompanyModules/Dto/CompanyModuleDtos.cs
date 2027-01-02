namespace api_server.CompanyModules
{
	public sealed class CompanyModuleDto
	{
		public required string Key { get; set; }
		public bool IsOn { get; set; }
		/// <summary>Of the last change; absent when the module was never switched.</summary>
		public DateTime? ChangedDate { get; set; }
		public string? ChangedByName { get; set; }
		/// <summary>What the last change did. Differs from <see cref="IsOn"/> when the company no longer has the service.</summary>
		public bool? ChangedIsOn { get; set; }

		public bool IsAvailable { get; set; }
		/// <summary>demo, noCharge, package, order, trial, free (never priced) or none.</summary>
		public string Basis { get; set; } = default!;
		/// <summary>Of the package that gives the service.</summary>
		public string? PackageName { get; set; }
		public bool IsPriced { get; set; }
		/// <summary>The operator that sells the service; only for a priced one.</summary>
		public string? SellerName { get; set; }
		public string? ProductName { get; set; }
		/// <summary>Per unit and month; absent when no price is set.</summary>
		public decimal? Price { get; set; }
		public string? Unit { get; set; }
		/// <summary>The volume prices.</summary>
		public List<ServiceTierDto> Tiers { get; set; } = [];
		/// <summary>The active packages that include the service.</summary>
		public List<ServicePackageOfferDto> IncludedIn { get; set; } = [];
		public bool CanStartTrial { get; set; }
		/// <summary>Of the running or ended trial, else of the one that can be started.</summary>
		public DateOnly? TrialLastDay { get; set; }
		public bool TrialEnded { get; set; }
		public bool CanRequest { get; set; }
		/// <summary>The price is known, and the company is not in the seller's account list.</summary>
		public bool ContactSeller { get; set; }
		public DateTime? RequestedAt { get; set; }
		/// <summary>An order charges for the service, or will.</summary>
		public bool IsPaid { get; set; }
		/// <summary>The monthly sum of the running charges of the service; absent without one.</summary>
		public decimal? PaidMonthly { get; set; }
		/// <summary>The last time the company asked to stop the charge, within the last 24 hours.</summary>
		public DateTime? StopAskedAt { get; set; }
	}

	public sealed class ServiceTierDto
	{
		public int FromQty { get; set; }
		public int? ToQty { get; set; }
		public decimal Price { get; set; }
	}

	public sealed class ServicePackageOfferDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public decimal? Price { get; set; }
		public string? Unit { get; set; }
		public int MinLicences { get; set; }
	}

	/// <summary>A package that holds every service the company pays for separately and costs less a month.</summary>
	public sealed class CheaperPackageDto
	{
		public required string Name { get; set; }
		public decimal PackageMonthly { get; set; }
		public decimal ServicesMonthly { get; set; }
	}

	public sealed class CompanyModulesDto
	{
		public required List<CompanyModuleDto> Modules { get; set; }
		/// <summary>The caller's own menu always shows everything.</summary>
		public bool SeesFullMenu { get; set; }
		public CheaperPackageDto? Cheaper { get; set; }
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
