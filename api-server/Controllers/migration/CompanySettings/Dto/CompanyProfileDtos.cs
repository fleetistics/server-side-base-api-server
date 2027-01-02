namespace api_server.CompanySettings
{
	public class CompanyLogoDto
	{
		/// <summary>The picture as a data URL; null when the company has none.</summary>
		public string? DataUrl { get; set; }
	}

	/// <summary>What a printed document shows of the company that issued it.</summary>
	public class LetterheadDto
	{
		public string? SupportEmail { get; set; }
		/// <summary>The line quotes print, e.g. "Service area: 50 miles around Tampa, FL".</summary>
		public string? ServiceArea { get; set; }
		public string? LogoDataUrl { get; set; }
	}
}
