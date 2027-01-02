namespace db_model.BillingManagement
{
	/// <summary>One payment recorded by the seller against an issued invoice. Never deleted; a wrong one is voided (IsVoid), which gives the amount back to the invoice's balance.</summary>
	public class BillingPayment
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		/// <summary>Copied from the invoice at insert, so the buyer's statement reads one table.</summary>
		public int BuyerCompanyId { get; set; }
		public int InvoiceId { get; set; }
		/// <summary>The return a payment with the method Return comes from.</summary>
		public int? ReturnId { get; set; }
		/// <summary>"PAY-2026-0001", from the same per-seller counter table as the documents (type Payment).</summary>
		public string Number { get; set; } = default!;
		public decimal Amount { get; set; }
		public DateOnly PaymentDate { get; set; }
		/// <summary>A <see cref="BillingPaymentMethod"/> id.</summary>
		public short MethodId { get; set; }
		public string? Reference { get; set; }
		public string? Note { get; set; }
		public bool IsVoid { get; set; }
		public DateTime? VoidedAt { get; set; }
		public int? VoidedByUserId { get; set; }
		public string? VoidReason { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
