namespace api_server.Assets
{
	/// <summary>The Asset Warranty Status report: the company's non-Sold assets, one row per warranty plus one "no coverage" row per asset without any, as of <see cref="Today"/>.</summary>
	public class AssetWarrantyReportDto
	{
		/// <summary>The company's today (its time zone); the report is "as of" this day.</summary>
		public DateOnly Today { get; set; }
		public List<AssetWarrantyReportRowDto> Rows { get; set; } = new();
	}
}
