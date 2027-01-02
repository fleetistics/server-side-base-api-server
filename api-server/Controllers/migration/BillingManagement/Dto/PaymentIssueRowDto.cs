namespace api_server.BillingManagement
{
	/// <summary>An account with past due invoices (stage past-due, serious, critical, suspended), or one open order invoice that is not due yet (stage watch).</summary>
	public class PaymentIssueRowDto
	{
		public required int BuyerCompanyId { get; set; }
		public required string AccountName { get; set; }
		public required string AccountNumber { get; set; }
		public required string Stage { get; set; }
		public required int InvoiceCount { get; set; }
		public required decimal PastDueAmount { get; set; }
		public required DateOnly OldestDueDate { get; set; }
		public required int OldestDaysPastDue { get; set; }
		public required bool IsSuspended { get; set; }
		/// <summary>The balance of the row's invoices.</summary>
		public required decimal OpenAmount { get; set; }
		/// <summary>The row's invoice and its order; an account row has them only with exactly one past due invoice.</summary>
		public int? InvoiceId { get; set; }
		public string? InvoiceNumber { get; set; }
		public int? OrderId { get; set; }
		/// <summary>The due date of a watch row's invoice, else the oldest one.</summary>
		public DateOnly? DueDate { get; set; }
		/// <summary>Every invoice the row stands for is marked as resolved.</summary>
		public bool IsResolved { get; set; }
		public DateTime? ResolvedAt { get; set; }
		public string? ResolvedByName { get; set; }
	}
}
