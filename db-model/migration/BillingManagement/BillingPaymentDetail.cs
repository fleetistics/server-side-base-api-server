namespace db_model.BillingManagement
{
	/// <summary>What a payment method records about one payment. Never a full card, routing or account number, or a security code. Kept when the payment is voided.</summary>
	public class BillingPaymentDetail
	{
		public int PaymentId { get; set; }
		public string? CardBrand { get; set; }
		/// <summary>Exactly four digits.</summary>
		public string? Last4 { get; set; }
		public string? AuthorizationCode { get; set; }
		/// <summary>The trace or confirmation number of an ACH or wire payment.</summary>
		public string? TraceNumber { get; set; }
		public string? BankName { get; set; }
		public string? CheckNumber { get; set; }
		public DateOnly? CheckDate { get; set; }
		public string? ReceiptNumber { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
