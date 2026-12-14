namespace api_server.CompanySettings
{
	/// <summary>The fixed list of company setting names. Any other name is refused (400 UnknownSetting).</summary>
	public static class CompanySettingNames
	{
		/// <summary>"Standard" or "Metric": the company default of the user preference with the same name.</summary>
		public const string Units = "units";
		/// <summary>IANA id from <see cref="SupportedTimeZones"/>.</summary>
		public const string TimeZone = "timeZone";
		/// <summary>"MM/DD/YYYY", "DD/MM/YYYY" or "YYYY-MM-DD".</summary>
		public const string DateFormat = "dateFormat";
		/// <summary>Seven { Day, Open, Opens, Closes } entries.</summary>
		public const string BusinessHours = "businessHours";
		/// <summary>Percent, 0 &lt;= rate &lt; 100, at most 3 decimals. Read by Billing, which copies it onto each document.</summary>
		public const string TaxRate = "taxRate";

		public static readonly IReadOnlyList<string> All = [Units, TimeZone, DateFormat, BusinessHours, TaxRate];

		public static bool IsKnown(string name) => All.Contains(name, StringComparer.Ordinal);
	}
}
