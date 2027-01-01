namespace api_server.BillingManagement
{
	public class InvoicePaymentDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required decimal Amount { get; set; }
		public required DateOnly PaymentDate { get; set; }
		public required short MethodId { get; set; }
		public required string MethodName { get; set; }
		public string? Reference { get; set; }
		public string? Note { get; set; }
		/// <summary>Null on payments recorded without details.</summary>
		public PaymentDetailsDto? Details { get; set; }
		public required bool IsVoid { get; set; }
		public DateTime? VoidedAt { get; set; }
		public string? VoidReason { get; set; }
		public required string CreatedByName { get; set; }
	}
}
