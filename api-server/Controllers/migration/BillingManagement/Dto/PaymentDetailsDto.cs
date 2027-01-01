namespace api_server.BillingManagement
{
	/// <summary>
	/// What a payment records by its method. Card: Last4 (required), CardBrand, AuthorizationCode. ACH: TraceNumber (required), BankName. Check: CheckNumber and CheckDate (required), BankName.
	/// Wire: TraceNumber (required). Cash: ReceiptNumber. Other: nothing. A field of another method is refused.
	/// </summary>
	public class PaymentDetailsDto
	{
		public string? CardBrand { get; set; }
		public string? Last4 { get; set; }
		public string? AuthorizationCode { get; set; }
		public string? TraceNumber { get; set; }
		public string? BankName { get; set; }
		public string? CheckNumber { get; set; }
		public DateOnly? CheckDate { get; set; }
		public string? ReceiptNumber { get; set; }
	}
}
