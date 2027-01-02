namespace db_model.CompanySettings
{
	/// <summary>The emails to customers a company may word itself.</summary>
	public static class EmailTemplateKind
	{
		public const short NewQuote = 1;
		public const short RevisedQuote = 2;
		public const short QuoteReminder = 3;
		public const short DocumentToSign = 4;
		public const short SignReminder = 5;
		public const short Max = 5;
	}

	public static class EmailTemplateLimits
	{
		public const int Subject = 150;
		public const int Text = 2000;
	}

	/// <summary>A company's own subject and opening text of one email. No row: the standard text.</summary>
	public class CompanyEmailTemplate
	{
		public int CompanyId { get; set; }
		public short KindId { get; set; }
		public required string Subject { get; set; }
		public required string Text { get; set; }
		public int UpdatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
