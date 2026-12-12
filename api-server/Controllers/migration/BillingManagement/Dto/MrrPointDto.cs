namespace api_server.BillingManagement
{
	/// <summary>One month of the MRR trend.</summary>
	public class MrrPointDto
	{
		public required DateOnly Month { get; set; }
		public required decimal Amount { get; set; }
	}
}
