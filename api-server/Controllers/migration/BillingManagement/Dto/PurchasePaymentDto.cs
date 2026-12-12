namespace api_server.BillingManagement
{
	/// <summary>A valid payment of an invoice, as the buyer sees it.</summary>
	public class PurchasePaymentDto
	{
		public required string Number { get; set; }
		public required decimal Amount { get; set; }
		public required DateOnly PaymentDate { get; set; }
		public required string MethodName { get; set; }
		public string? Reference { get; set; }
	}
}
