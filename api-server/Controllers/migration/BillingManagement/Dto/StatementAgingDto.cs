namespace api_server.BillingManagement
{
	/// <summary>The open balance by days past due, as of the statement's AsOf date.</summary>
	public class StatementAgingDto
	{
		public required decimal Current { get; set; }
		public required decimal Days1To30 { get; set; }
		public required decimal Days31To60 { get; set; }
		public required decimal Days61To90 { get; set; }
		public required decimal Over90 { get; set; }
		public required decimal Total { get; set; }
	}
}
