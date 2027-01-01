namespace api_server.Jobs
{
	/// <summary>One payment received for an invoice of a job. A void payment stays in the list.</summary>
	public class JobPaymentRowDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required decimal Amount { get; set; }
		public required DateOnly PaymentDate { get; set; }
		public required short MethodId { get; set; }
		public required string MethodName { get; set; }
		public string? Reference { get; set; }
		public required bool IsVoid { get; set; }
		public string? VoidReason { get; set; }
		public required int InvoiceId { get; set; }
		public required string InvoiceNumber { get; set; }
		/// <summary>The customer's name as copied onto the invoice.</summary>
		public required string CustomerName { get; set; }
		public required int JobId { get; set; }
		public required int JobNumber { get; set; }
		public required string JobTitle { get; set; }
	}

	public class JobPaymentPageDto
	{
		public required List<JobPaymentRowDto> Items { get; set; }
		/// <summary>Rows matching the filters and the search.</summary>
		public required int TotalMatching { get; set; }
		/// <summary>All rows of the company, void ones included.</summary>
		public required int All { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
	}

	/// <summary>Figures over all valid payments of the company's job invoices; void payments are in none of them.</summary>
	public class JobPaymentSummaryDto
	{
		public required decimal Total { get; set; }
		public required int Count { get; set; }
		public required decimal MonthTotal { get; set; }
		public required int MonthCount { get; set; }
		public required decimal Average { get; set; }
		/// <summary>The method with the largest amount; empty without payments.</summary>
		public short? TopMethodId { get; set; }
		public string? TopMethodName { get; set; }
		public required decimal TopMethodAmount { get; set; }
	}
}
