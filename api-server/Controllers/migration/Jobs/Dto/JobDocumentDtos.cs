namespace api_server.Jobs
{
	public static class JobDocumentStage
	{
		public const string Quote = "quote", WorkOrder = "workorder", Invoice = "invoice";
		/// <summary>The sets behind the summary's figures: draft and sent quotes, work orders in progress, billed invoices and invoices with a balance.</summary>
		public const string OpenQuotes = "open-quotes", ActiveWorkOrders = "active-workorders", BilledInvoices = "billed", OutstandingInvoices = "outstanding";
	}

	/// <summary>One document of a job: its quote, its work order (the job itself) or its invoice.</summary>
	public class JobDocumentRowDto
	{
		/// <summary>quote, workorder or invoice.</summary>
		public required string Stage { get; set; }
		/// <summary>Of the quote or the invoice; of the job for a work order.</summary>
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required int JobId { get; set; }
		public required int JobNumber { get; set; }
		public required string JobTitle { get; set; }
		public required string CustomerName { get; set; }
		public required string ContactName { get; set; }
		/// <summary>The document's total; for a work order the job's, which is without tax.</summary>
		public required decimal Total { get; set; }
		/// <summary>Quotes and invoices.</summary>
		public short? StatusId { get; set; }
		/// <summary>A sent quote past its expiry date.</summary>
		public bool IsExpired { get; set; }
		/// <summary>Invoices only.</summary>
		public string? ShownStatus { get; set; }
		/// <summary>Work orders only.</summary>
		public short? StepId { get; set; }
		public required DateTime Updated { get; set; }
	}

	public class JobDocumentPageDto
	{
		public required List<JobDocumentRowDto> Items { get; set; }
		public required int TotalMatching { get; set; }
		/// <summary>Every document, whatever the stage and search.</summary>
		public required int All { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
	}

	public class JobDocumentSummaryDto
	{
		/// <summary>Quotes that are Draft or Sent.</summary>
		public required int Quotes { get; set; }
		/// <summary>Work orders in progress.</summary>
		public required int WorkOrders { get; set; }
		/// <summary>Invoices that are Issued or Closed.</summary>
		public required int Invoices { get; set; }
		/// <summary>The same figure as on Jobs &gt; Invoices.</summary>
		public required decimal Outstanding { get; set; }
	}

	/// <summary>The head of a printed document: the session's company.</summary>
	public class JobDocumentSellerDto
	{
		public required string Name { get; set; }
		public string? Address { get; set; }
		public string? Phone { get; set; }
	}
}
