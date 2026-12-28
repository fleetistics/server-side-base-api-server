namespace api_server.CitizenManager
{
	/// <summary>The public form of the company, as its members set it up.</summary>
	public sealed class CitizenReportFormDto
	{
		public required string CompanyName { get; set; }
		public bool IsOn { get; set; }
		public required string Title { get; set; }
		public string? Introduction { get; set; }
		/// <summary>Absent before the first save, as <see cref="Version"/>.</summary>
		public string? Key { get; set; }
		public string? Version { get; set; }
	}

	public sealed class CitizenReportFormSaveDto
	{
		public bool? IsOn { get; set; }
		public string? Title { get; set; }
		public string? Introduction { get; set; }
		public string? Version { get; set; }
	}

	public sealed class CitizenReportLinkDto
	{
		public string? Version { get; set; }
	}

	public sealed class CitizenPublicCategoryDto
	{
		public required string Code { get; set; }
		public required string AreaCode { get; set; }
		public required string Name { get; set; }
		public required IReadOnlyList<CitizenSub> Subs { get; set; }
	}

	/// <summary>All a person who is not signed in learns about a company.</summary>
	public sealed class CitizenPublicFormDto
	{
		public required string CompanyName { get; set; }
		public required string Title { get; set; }
		public string? Introduction { get; set; }
		public required IReadOnlyList<CitizenArea> Areas { get; set; }
		public required List<CitizenPublicCategoryDto> Categories { get; set; }
	}

	/// <summary>The part "report" of a sent report.</summary>
	public sealed class CitizenPublicReportDto
	{
		public Guid? SubmissionId { get; set; }
		public string? CategoryCode { get; set; }
		public string? SubCode { get; set; }
		public string? Description { get; set; }
		public string? Location { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public bool IsAnonymous { get; set; }
		public string? ReporterName { get; set; }
		public string? ReporterEmail { get; set; }
		public string? ReporterPhone { get; set; }
		public bool WantsReceipt { get; set; }
		/// <summary>Hidden on the page: only a robot fills it.</summary>
		public string? Website { get; set; }
	}

	public sealed class CitizenPublicReceiptDto
	{
		public required string CaseNumber { get; set; }
		public bool ReceiptQueued { get; set; }
	}
}
