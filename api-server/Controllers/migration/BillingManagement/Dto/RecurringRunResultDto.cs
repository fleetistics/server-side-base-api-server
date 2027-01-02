namespace api_server.BillingManagement
{
	/// <summary>One call bills at most 200 buyers. Call again while HasMore is true.</summary>
	public class RecurringRunResultDto
	{
		public required DateOnly Month { get; set; }
		public required int InvoicesCreated { get; set; }
		public required int ChargesBilled { get; set; }
		/// <summary>Due charges of that month that already had a claim, counted at the start of the call.</summary>
		public required int ChargesAlreadyBilled { get; set; }
		public required bool HasMore { get; set; }
		/// <summary>The application access fee in the drafts this call made.</summary>
		public decimal AccessFee { get; set; }
	}
}
