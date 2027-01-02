namespace api_server.CompanyModules
{
	public sealed class ServiceProductOptionDto
	{
		public int Id { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public decimal Price { get; set; }
		public required string Unit { get; set; }
	}

	public sealed class ServiceOfferDto
	{
		public required string Key { get; set; }
		public required string Name { get; set; }
		public int? ProductId { get; set; }
		public string? ProductName { get; set; }
		public decimal? Price { get; set; }
		public string? Unit { get; set; }
		public bool IsOffered { get; set; }
		public int TrialDays { get; set; }
		public long Version { get; set; }
		public bool IsPriced { get; set; }
		/// <summary>Companies by the basis they have the service on.</summary>
		public int NoCharge { get; set; }
		public int Package { get; set; }
		public int Order { get; set; }
		public int Trial { get; set; }
	}

	public sealed class ServiceOffersDto
	{
		public required List<ServiceOfferDto> Services { get; set; }
		/// <summary>The products a service or a package can be linked to: the operator's own, active, recurring, with a price.</summary>
		public required List<ServiceProductOptionDto> Products { get; set; }
	}

	public sealed class ServiceOfferSaveDto
	{
		public int? ProductId { get; set; }
		public bool? IsOffered { get; set; }
		public int? TrialDays { get; set; }
		public long? Version { get; set; }
		/// <summary>For the first product: the number the person confirmed.</summary>
		public int? Companies { get; set; }
	}

	public sealed class ServicePricingPreviewDto
	{
		public int Companies { get; set; }
		public decimal Price { get; set; }
		public required string Unit { get; set; }
	}

	public sealed class ServicePackageDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public string? Text { get; set; }
		public int ProductId { get; set; }
		public string? ProductName { get; set; }
		public decimal? Price { get; set; }
		public string? Unit { get; set; }
		public int MinLicences { get; set; }
		public bool IsActive { get; set; }
		public required List<string> ServiceKeys { get; set; }
		public int Accounts { get; set; }
		public long Version { get; set; }
	}

	public sealed class ServicePackagesDto
	{
		public required List<ServicePackageDto> Packages { get; set; }
		public required List<ServiceProductOptionDto> Products { get; set; }
	}

	public sealed class ServicePackageSaveDto
	{
		public string? Name { get; set; }
		public string? Text { get; set; }
		public int? ProductId { get; set; }
		public int? MinLicences { get; set; }
		public bool? IsActive { get; set; }
		public List<string>? ServiceKeys { get; set; }
		public long? Version { get; set; }
	}

	public sealed class AccountPlanDto
	{
		public int CompanyId { get; set; }
		public required string PackageName { get; set; }
	}

	public sealed class AccountServiceDto
	{
		public required string Key { get; set; }
		public required string Name { get; set; }
		/// <summary>demo, noCharge, package, order, trial, free (never priced) or none.</summary>
		public required string Basis { get; set; }
		public bool IsPriced { get; set; }
		public bool IsAvailable { get; set; }
		public bool IsOn { get; set; }
		public DateOnly? TrialLastDay { get; set; }
		/// <summary>From the account's active charges of its orders; absent without one.</summary>
		public decimal? Monthly { get; set; }
		public bool HasNoCharge { get; set; }
	}

	public sealed class AccountServicesDto
	{
		public int CompanyId { get; set; }
		public required string Name { get; set; }
		public long Version { get; set; }
		public int? PackageId { get; set; }
		public string? PackageName { get; set; }
		public DateTime? FromDate { get; set; }
		/// <summary>The active charge for the package's product; absent without one.</summary>
		public decimal? PackageMonthly { get; set; }
		public required List<AccountPackageOptionDto> Packages { get; set; }
		public required List<AccountServiceDto> Services { get; set; }
	}

	public sealed class AccountPackageOptionDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
	}

	public sealed class PackagePreviewDto
	{
		public required List<string> Added { get; set; }
		public required List<string> Pausing { get; set; }
		public required List<string> PaidSeparately { get; set; }
	}

	public sealed class AccountPackageSaveDto
	{
		/// <summary>Null takes the package off.</summary>
		public int? PackageId { get; set; }
		public long? Version { get; set; }
	}

	public sealed class AccountNoChargeDto
	{
		public bool? Given { get; set; }
		public long? Version { get; set; }
	}
}
