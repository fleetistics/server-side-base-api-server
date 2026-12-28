namespace api_server.Dashboard
{
	public sealed class DashboardLayoutDto
	{
		public string Dashboard { get; set; } = default!;
		public List<string> WidgetOrder { get; set; } = [];
		public List<string> HiddenWidgets { get; set; } = [];
	}

	public sealed class DashboardLayoutPutDto
	{
		public List<string>? WidgetOrder { get; set; }
		public List<string>? HiddenWidgets { get; set; }
	}

	public sealed class DashboardCountDto
	{
		/// <summary>A status or step id of the widget's subject.</summary>
		public short Id { get; set; }
		public int Count { get; set; }
	}

	public sealed class DashboardNamedDto
	{
		/// <summary>The key of the row in the widget's table: an asset, a person or a customer.</summary>
		public string Id { get; set; } = default!;
		public string Name { get; set; } = default!;
		public decimal Value { get; set; }
	}

	public sealed class DashboardAssetsDto
	{
		/// <summary>The assets per status, sold ones left out.</summary>
		public List<DashboardCountDto> Statuses { get; set; } = [];
	}

	public sealed class LifecycleAgeDto
	{
		/// <summary>Whole years; null for an asset whose age is unknown.</summary>
		public int? Years { get; set; }
		public int Count { get; set; }
	}

	public sealed class LifecycleDto
	{
		public int Assets { get; set; }
		/// <summary>Of the assets with a known age; null when there is none.</summary>
		public decimal? AverageAgeYears { get; set; }
		public int UnknownAge { get; set; }
		public int WithTarget { get; set; }
		public int Due { get; set; }
		public int Soon { get; set; }
		public List<LifecycleAgeDto> Ages { get; set; } = [];
		/// <summary>The highest shares of a distance or engine-hour target, in percent.</summary>
		public List<DashboardNamedDto> ShareUsed { get; set; } = [];
		/// <summary>Assets with a distance or engine-hour target and no reading.</summary>
		public int ShareUnknown { get; set; }
	}

	public sealed class LifecycleAssetDto
	{
		public int Id { get; set; }
		public string AssetCode { get; set; } = default!;
		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public int? AgeYears { get; set; }
		public double? OdometerMeters { get; set; }
		public double? EngineSeconds { get; set; }
		public short? TurnoverKindId { get; set; }
		public DateOnly? TargetDate { get; set; }
		public double? TargetMeters { get; set; }
		public double? TargetEngineSeconds { get; set; }
		public decimal? SharePercent { get; set; }
		public bool Due { get; set; }
		public bool Soon { get; set; }
	}

	public sealed class LifecyclePageDto
	{
		public List<LifecycleAssetDto> Items { get; set; } = [];
		public int Total { get; set; }
		public int PageSize { get; set; }
	}

	public sealed class DashboardJobDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public string Title { get; set; } = default!;
		public string Customer { get; set; } = default!;
		public short KindId { get; set; }
		public short StepId { get; set; }
		public DateOnly? PlannedDate { get; set; }
	}

	public sealed class DashboardJobsDto
	{
		public List<DashboardCountDto> Steps { get; set; } = [];
		public List<DashboardCountDto> Kinds { get; set; } = [];
		/// <summary>The customers with the most customer jobs, cancelled ones left out.</summary>
		public List<DashboardNamedDto> Customers { get; set; } = [];
		public List<DashboardJobDto> Upcoming { get; set; } = [];
		public int UpcomingTotal { get; set; }
	}

	public sealed class DashboardJobPageDto
	{
		public List<DashboardJobDto> Items { get; set; } = [];
		public int Total { get; set; }
		public int PageSize { get; set; }
	}

	public sealed class DashboardWeekDto
	{
		public DateOnly Start { get; set; }
		public int Planned { get; set; }
		public int Completed { get; set; }
	}

	public sealed class DashboardJobProgressDto
	{
		/// <summary>Eight weeks from Monday, oldest first; the last one is not over.</summary>
		public List<DashboardWeekDto> Weeks { get; set; } = [];
		/// <summary>Completed jobs per person in the 30 days up to today.</summary>
		public List<DashboardNamedDto> People { get; set; } = [];
		public DateOnly From { get; set; }
		public DateOnly Today { get; set; }
	}

	public sealed class DashboardStockDto
	{
		public List<DashboardCountDto> Statuses { get; set; } = [];
		public List<DashboardNamedDto> HighestValue { get; set; } = [];
	}

	public sealed class DashboardAgingDto
	{
		public decimal Current { get; set; }
		public decimal Days30 { get; set; }
		public decimal Days60 { get; set; }
		public decimal Days90 { get; set; }
		public decimal Older { get; set; }
		public decimal Total { get; set; }
		public List<DashboardNamedDto> Accounts { get; set; } = [];
	}

	public sealed class DashboardMonthDto
	{
		public DateOnly Month { get; set; }
		public decimal Amount { get; set; }
	}

	public sealed class DashboardInvoicedDto
	{
		/// <summary>Twelve months, oldest first; the last one is not over.</summary>
		public List<DashboardMonthDto> Months { get; set; } = [];
	}

	public sealed class DashboardGrowthDto
	{
		public int BuyerCompanyId { get; set; }
		public string Name { get; set; } = default!;
		public decimal Before { get; set; }
		public decimal Now { get; set; }
	}

	public sealed class DashboardRevenueDto
	{
		public decimal Mrr { get; set; }
		public decimal AnnualRunRate { get; set; }
		public int ActiveCharges { get; set; }
		/// <summary>Against <see cref="CompareMonth"/>, the last complete month; null when that month has no amount.</summary>
		public decimal? MrrChangePercent { get; set; }
		public DateOnly CompareMonth { get; set; }
		public List<DashboardMonthDto> Trend { get; set; } = [];
		public List<DashboardNamedDto> Products { get; set; } = [];
		public List<DashboardNamedDto> TopAccounts { get; set; } = [];
		/// <summary>The accounts whose invoiced charges grew most from the month before <see cref="CompareMonth"/> to it.</summary>
		public List<DashboardGrowthDto> Growth { get; set; } = [];
	}
}
