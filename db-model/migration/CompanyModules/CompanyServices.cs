namespace db_model.CompanyModules
{
	public static class CompanyServiceLimits
	{
		public const int PackageName = 100;
		public const int PackageText = 1000;
		public const int LogValue = 500;
		public const int TrialDaysDefault = 30;
		public const int TrialDaysMax = 365;
		public const int MinLicencesMax = 1_000_000;
	}

	/// <summary>Why a company has a service.</summary>
	public static class CompanyServiceBasis
	{
		public const short NoCharge = 1;
		public const short Package = 2;
		public const short Order = 3;
		public const short Trial = 4;
	}

	public static class CompanyServiceChangeKind
	{
		public const short Offer = 1;
		public const short Package = 2;
		public const short AccountPackage = 3;
		public const short NoChargeEnded = 4;
		public const short NoChargeGiven = 5;
		public const short StopAsked = 6;
		public const short TrialStarted = 7;
	}

	/// <summary>The price of a service: one row per service key. A service that has never had one is on by default and free.</summary>
	public class CompanyServiceOffer
	{
		public int Id { get; set; }
		public string ServiceKey { get; set; } = default!;
		/// <summary>The operator whose product it is.</summary>
		public int OwnerCompanyId { get; set; }
		public int ProductId { get; set; }
		public bool IsOffered { get; set; }
		/// <summary>0 = no trial.</summary>
		public int TrialDays { get; set; }
		/// <summary>Set with the first product and never cleared.</summary>
		public DateTime? PricedAt { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class CompanyServicePackage
	{
		public int Id { get; set; }
		public int OwnerCompanyId { get; set; }
		public string Name { get; set; } = default!;
		public string? Text { get; set; }
		public int ProductId { get; set; }
		public int MinLicences { get; set; }
		public bool IsActive { get; set; }
		public List<string> ServiceKeys { get; set; } = [];
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The package of an account: one open row per account; old rows are ended, not deleted.</summary>
	public class CompanyAccountPackage
	{
		public int Id { get; set; }
		public int OwnerCompanyId { get; set; }
		public int CompanyId { get; set; }
		public int PackageId { get; set; }
		public DateTime FromDate { get; set; }
		public int SetByUserId { get; set; }
		public DateTime? EndedDate { get; set; }
		public int? EndedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One reason why a company has a service (<see cref="CompanyServiceBasis"/>). Rows are ended, never deleted.</summary>
	public class CompanyServiceGrant
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string ServiceKey { get; set; } = default!;
		public short BasisId { get; set; }
		public int? PackageId { get; set; }
		public int? OrderLineId { get; set; }
		/// <summary>UTC; the trial is over from this moment.</summary>
		public DateTime? TrialEndsAt { get; set; }
		public DateTime CreationDate { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime? EndedDate { get; set; }
		public int? EndedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Who changed offers, packages and accounts. Rows are only added.</summary>
	public class CompanyServiceChange
	{
		public int Id { get; set; }
		public int OwnerCompanyId { get; set; }
		public int? CompanyId { get; set; }
		public string? ServiceKey { get; set; }
		public int? PackageId { get; set; }
		public short KindId { get; set; }
		public string? OldValue { get; set; }
		public string? NewValue { get; set; }
		public int UserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
