namespace api_server.SalesManagement
{
	public sealed class SalesReportQuery
	{
		/// <summary>Sales Activity only: the period, in the company's days. Default: the last 30 days.</summary>
		public DateOnly? From { get; set; }
		public DateOnly? To { get; set; }
		public int Page { get; set; } = 1;
	}

	/// <summary>One bar or slice: a count, and a value where the report sums money.</summary>
	public sealed class SalesReportGroupDto
	{
		public int? Id { get; set; }
		public string Name { get; set; } = default!;
		public int Count { get; set; }
		public decimal Value { get; set; }
	}

	public sealed class SalesReportEntryDto
	{
		public int Id { get; set; }
		public string CompanyName { get; set; } = default!;
		public string? Source { get; set; }
		public short TemperatureId { get; set; }
		public string? OwnerName { get; set; }
		public int? FleetVehicles { get; set; }
		public decimal EstimatedValue { get; set; }
		public DateTime Added { get; set; }
		public int OpenOpportunities { get; set; }
	}

	/// <summary>The Prospects or the Leads report, as they are now.</summary>
	public sealed class SalesPipelineReportDto
	{
		public int Count { get; set; }
		public int Hot { get; set; }
		/// <summary>Of the companies that have a fleet size; 0 when none has.</summary>
		public int AverageFleet { get; set; }
		public decimal Value { get; set; }
		public int OpenOpportunities { get; set; }
		public required List<SalesReportGroupDto> BySource { get; set; }
		public required List<SalesReportGroupDto> ByTemperature { get; set; }
		public required List<SalesReportGroupDto> ByOwner { get; set; }
		public required List<SalesReportEntryDto> Items { get; set; }
		public int PageSize { get; set; }
	}

	public sealed class SalesReportActivityDto
	{
		public int Id { get; set; }
		public DateTime At { get; set; }
		public short TypeId { get; set; }
		public string Subject { get; set; } = default!;
		public string CompanyName { get; set; } = default!;
		public string? UserName { get; set; }
	}

	/// <summary>Completed sales activities of the period.</summary>
	public sealed class SalesActivityReportDto
	{
		public DateOnly From { get; set; }
		public DateOnly To { get; set; }
		public int Total { get; set; }
		public int Calls { get; set; }
		public int Meetings { get; set; }
		public int People { get; set; }
		public required List<SalesReportGroupDto> ByType { get; set; }
		public required List<SalesReportGroupDto> ByPerson { get; set; }
		public required List<SalesReportActivityDto> Items { get; set; }
		public int PageSize { get; set; }
	}

	public sealed class SalesMonthDto
	{
		/// <summary>The first day of the month.</summary>
		public DateOnly Month { get; set; }
		public int Count { get; set; }
		public decimal Value { get; set; }
	}

	public sealed class SalesPerformanceReportDto
	{
		public decimal OpenValue { get; set; }
		public decimal WeightedValue { get; set; }
		public int Won { get; set; }
		public decimal WonValue { get; set; }
		public int Lost { get; set; }
		/// <summary>Won of won and lost, 0 to 1; null before a deal is closed.</summary>
		public decimal? WinRate { get; set; }
		public decimal AcceptedQuoteValue { get; set; }
		public decimal Collected { get; set; }
		public decimal Outstanding { get; set; }
		/// <summary>The last six months, oldest first, by the day the deal was closed.</summary>
		public required List<SalesMonthDto> WonByMonth { get; set; }
		/// <summary>The open opportunities.</summary>
		public required List<SalesReportGroupDto> OpenByStage { get; set; }
	}

	/// <summary>What there is now; not a history of one group of leads.</summary>
	public sealed class SalesFunnelReportDto
	{
		public int InPipeline { get; set; }
		public int LeadsAndCustomers { get; set; }
		public int Opportunities { get; set; }
		public int QuotesSent { get; set; }
		public int QuotesAccepted { get; set; }
		public int Won { get; set; }
	}

	public sealed class SalesLeaderDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
		public decimal WonValue { get; set; }
		public int WonDeals { get; set; }
		public decimal OpenValue { get; set; }
		public int OpenDeals { get; set; }
		public int AcceptedQuotes { get; set; }
		public int Activities { get; set; }
	}
}
