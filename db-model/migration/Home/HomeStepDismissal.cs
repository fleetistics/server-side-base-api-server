namespace db_model.Home
{
	/// <summary>
	/// A suggested next step one person of a company dismissed, with the state of the record they saw. The step stays hidden while the record is in that
	/// state.
	/// </summary>
	public class HomeStepDismissal
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		public string Kind { get; set; } = default!;
		/// <summary>A job or a request, by <see cref="Kind"/>.</summary>
		public int RecordId { get; set; }
		public int RecordVersion { get; set; }
		/// <summary>The invoices of the job, void ones included; 0 for the kinds that do not depend on them.</summary>
		public int InvoiceCount { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class HomeStepKinds
	{
		public const string Assessment = "assessment", Invoice = "invoice", Hold = "hold";
		public const int Length = 20;
	}
}
