namespace db_model.CitizenManager
{
	public static class CitizenReportFormLimits
	{
		public const int Title = 120;
		public const int Introduction = 1000;
		public const int Key = 64;
	}

	/// <summary>The public "Report a Problem" form of a company. A company without a row has the form switched off.</summary>
	public class CitizenReportForm
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public bool IsOn { get; set; }
		public string Title { get; set; } = default!;
		public string? Introduction { get; set; }
		/// <summary>The secret part of the form's link: 24 random bytes in hex.</summary>
		public string Key { get; set; } = default!;
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		/// <summary>The version of the row.</summary>
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A report received by the public form, so that a repeated sending makes no second case. No network address is kept.</summary>
	public class CitizenReportSubmission
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Made by the sender's page, one per report.</summary>
		public Guid SubmissionId { get; set; }
		public int CaseId { get; set; }
		public bool ReceiptQueued { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
