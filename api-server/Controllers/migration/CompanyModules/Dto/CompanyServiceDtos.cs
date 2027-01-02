namespace api_server.CompanyModules
{
	public sealed class ServiceRequestDto
	{
		public int? Quantity { get; set; }
	}

	/// <summary>Admin &gt; Subscription: the package of the caller's company and the ones it can ask for.</summary>
	public sealed class CompanyPlanDto
	{
		public string? PackageName { get; set; }
		public DateTime? FromDate { get; set; }
		public List<string> ServiceKeys { get; set; } = [];
		public required List<CompanyPlanOptionDto> Packages { get; set; }
	}

	public sealed class CompanyPlanOptionDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public string? Text { get; set; }
		public required List<string> ServiceKeys { get; set; }
		public decimal? Price { get; set; }
		public string? Unit { get; set; }
		public int MinLicences { get; set; }
		public int ProductId { get; set; }
		public int SellerCompanyId { get; set; }
		/// <summary>The company is in the seller's account list and the price is set: Quick Order takes it.</summary>
		public bool CanOrder { get; set; }
		public bool IsCurrent { get; set; }
	}
}
