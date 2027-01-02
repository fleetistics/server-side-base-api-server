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

		/// <summary>True or false: whether a new expense waits for approval. False when not set.</summary>
		public const string ExpenseApprovalRequired = "expenseApprovalRequired";
		/// <summary>Dollars per mile, above 0 and below 100, at most 3 decimals. 0.70 when not set.</summary>
		public const string ExpenseMileageRate = "expenseMileageRate";

		/// <summary>The address customers answer to; printed on documents and the reply address of customer emails.</summary>
		public const string SupportEmail = "supportEmail";
		/// <summary>The user id of the member who owns the account. Information only.</summary>
		public const string AccountOwner = "accountOwner";
		/// <summary>{ Base, Radius }: where the company works from and how many miles around; printed on quotes.</summary>
		public const string ServiceArea = "serviceArea";

		/// <summary>Minutes a new customer job is planned for: 30, 60 or 120.</summary>
		public const string DefaultVisitMinutes = "defaultVisitMinutes";

		public static readonly IReadOnlyList<string> All = [Units, TimeZone, DateFormat, BusinessHours, TaxRate, ExpenseApprovalRequired, ExpenseMileageRate, SupportEmail, AccountOwner, ServiceArea, DefaultVisitMinutes];

		public static bool IsKnown(string name) => All.Contains(name, StringComparer.Ordinal);
	}
}
