namespace api_server.SalesManagement
{
	public sealed class SalesInvoiceListQuery
	{
		/// <summary>draft, sent (issued, nothing paid, not past due), partial, paid, overdue, void, unpaid (issued with a balance), collected (with a payment); anything else is all.</summary>
		public string? Status { get; set; }
		/// <summary>Number, customer or quote number.</summary>
		public string? Search { get; set; }
		/// <summary>date (default), number, customer, due, total.</summary>
		public string? Sort { get; set; }
		public bool Descending { get; set; } = true;
		public int Page { get; set; } = 1;
	}

	public sealed class SalesInvoiceRowDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public string CompanyName { get; set; } = default!;
		public string? QuoteNumber { get; set; }
		public string OwnerName { get; set; } = default!;
		/// <summary>Null on a draft.</summary>
		public DateOnly? IssueDate { get; set; }
		public DateOnly? DueDate { get; set; }
		public decimal Total { get; set; }
		public decimal Balance { get; set; }
		/// <summary>draft, open, partial, paid, past-due, void, closed.</summary>
		public string ShownStatus { get; set; } = default!;
	}

	/// <summary>The figures of all Sales invoices the user sees.</summary>
	public sealed class SalesInvoiceSummaryDto
	{
		public int Count { get; set; }
		public int OutstandingCount { get; set; }
		public decimal Outstanding { get; set; }
		public int OverdueCount { get; set; }
		public decimal Overdue { get; set; }
		public decimal Collected { get; set; }
	}

	public sealed class SalesInvoicePageDto
	{
		public required List<SalesInvoiceRowDto> Items { get; set; }
		public int Total { get; set; }
		public int PageSize { get; set; }
		public required SalesInvoiceSummaryDto Summary { get; set; }
	}

	public sealed class SalesDashboardDto
	{
		/// <summary>The open value of the Pipeline tab.</summary>
		public decimal PipelineOpenValue { get; set; }
		/// <summary>The open value of the Opportunities tab.</summary>
		public decimal OpportunityOpenValue { get; set; }
		/// <summary>Sent quotes that have not expired.</summary>
		public int QuotesAwaiting { get; set; }
		public decimal QuotesAwaitingValue { get; set; }
		public int InvoicesOutstandingCount { get; set; }
		public decimal InvoicesOutstanding { get; set; }
	}

	public sealed class SalesActivityListQuery
	{
		public int? UserId { get; set; }
		/// <summary>overdue, today, upcoming; anything else is all.</summary>
		public string? Status { get; set; }
		public int Page { get; set; } = 1;
	}

	public sealed class SalesActivityRowDto
	{
		public int Id { get; set; }
		public string Subject { get; set; } = default!;
		public short TypeId { get; set; }
		public short PriorityId { get; set; }
		public DateTime StartAt { get; set; }
		public int CompanyId { get; set; }
		public string CompanyName { get; set; } = default!;
		public string? ContactName { get; set; }
		/// <summary>The assigned person, else the creator.</summary>
		public string? UserName { get; set; }
		/// <summary>overdue, today or upcoming, by the day in the company's time zone.</summary>
		public string Bucket { get; set; } = default!;
	}

	public sealed class SalesActivityPageDto
	{
		public required List<SalesActivityRowDto> Items { get; set; }
		public int Total { get; set; }
		public int PageSize { get; set; }
		/// <summary>The three figures, with the user filter and without the status filter.</summary>
		public int Overdue { get; set; }
		public int DueToday { get; set; }
		public int Upcoming { get; set; }
		/// <summary>Everyone with an open sales activity.</summary>
		public required List<SalesOptionDto> Users { get; set; }
	}
}
