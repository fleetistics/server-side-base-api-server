namespace api_server.CompanyManagement
{
	/// <summary>One link of the caller's company. "Expired" is not stored or computed here: the portal compares <see cref="ExpirationDate"/> with the company's today.</summary>
	public class LinkDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
		public required string Url { get; set; }
		public string? Description { get; set; }
		/// <summary>The last valid day (yyyy-MM-dd); absent = Indefinite.</summary>
		public DateOnly? ExpirationDate { get; set; }
		/// <summary>Unix time, seconds.</summary>
		public required DateTime CreationDate { get; set; }
	}
}
