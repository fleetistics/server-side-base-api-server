namespace db_model.CompanyManagement
{
	/// <summary>A link to another place that a company keeps, with an optional last valid day. Nothing disables or deletes an expired link.</summary>
	public class Link
	{
		public int Id { get; set; }
		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>Trimmed, 1..100.</summary>
		public string Name { get; set; } = default!;
		/// <summary>Trimmed, at most 2,000; an absolute http or https URL with a host and no credentials. Stored as entered.</summary>
		public string Url { get; set; } = default!;
		/// <summary>Trimmed, at most 500; null when empty.</summary>
		public string? Description { get; set; }
		/// <summary>The last valid day; null = Indefinite. 1900-01-01..2199-12-31.</summary>
		public DateOnly? ExpirationDate { get; set; }
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
