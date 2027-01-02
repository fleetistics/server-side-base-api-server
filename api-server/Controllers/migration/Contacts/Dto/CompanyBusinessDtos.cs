namespace api_server.Controllers.migration.Contacts.Dto
{
	/// <summary>
	/// Which sources a business list covers. The portal sends the ones the person can open; not sent = all of them.
	/// Quotes: platform, job, sales. The work overview also takes orders, jobs and invoices.
	/// </summary>
	public class CompanySourcesQuery
	{
		public List<string> Sources { get; set; } = new();
		/// <summary>Invoices of jobs only.</summary>
		public bool JobInvoicesOnly { get; set; }
	}

	public class CompanyListQuery : CompanySourcesQuery
	{
		/// <summary>In the number.</summary>
		public string? Search { get; set; }
		/// <summary>Quotes: "open" (Draft and Sent). Work overview: "active". Not sent: all.</summary>
		public string? Status { get; set; }
		/// <summary>number, date (default), expiry (quotes), items, amount or status.</summary>
		public string? Sort { get; set; }
		public bool Descending { get; set; } = true;
		/// <summary>From 1.</summary>
		public int Page { get; set; } = 1;
		/// <summary>1 to 100.</summary>
		public int PageSize { get; set; } = 25;
	}

	public class CompanyWorkQuery : CompanyListQuery
	{
		/// <summary>One type chip: quote, order, job or invoice. Not sent: all.</summary>
		public string? Type { get; set; }
	}

	public class CompanyPagingQuery : CompanySourcesQuery
	{
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = 25;
	}

	public class CompanyScheduleQuery : CompanyPagingQuery
	{
		/// <summary>all (default), overdue, upcoming or completed.</summary>
		public string? View { get; set; }
	}

	public class CompanyQuoteDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		/// <summary>1 Platform, 2 Job, 3 Sales.</summary>
		public required short ContextId { get; set; }
		/// <summary>A quote of Quotes &amp; Orders (it has its own window).</summary>
		public required bool HasSalesQuote { get; set; }
		/// <summary>draft, sent, expired, accepted, declined, fulfilling, complete or cancelled.</summary>
		public required string State { get; set; }
		public required DateOnly IssueDate { get; set; }
		public DateOnly? ExpiryDate { get; set; }
		public required int Items { get; set; }
		public required decimal Total { get; set; }
	}

	public class CompanyQuotePageDto
	{
		public required List<CompanyQuoteDto> Items { get; set; }
		public required int Total { get; set; }
	}

	public class CompanyOrderDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		/// <summary>open, completed or cancelled.</summary>
		public required string State { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required int Items { get; set; }
		public required decimal Total { get; set; }
	}

	public class CompanyOrderPageDto
	{
		public required List<CompanyOrderDto> Items { get; set; }
		public required int Total { get; set; }
	}

	public class CompanyWorkRowDto
	{
		/// <summary>quote, order, job or invoice.</summary>
		public required string Type { get; set; }
		public required int Id { get; set; }
		/// <summary>The document number, or the job number.</summary>
		public required string Number { get; set; }
		/// <summary>The job's title.</summary>
		public string? Title { get; set; }
		public required DateOnly Date { get; set; }
		public required decimal Total { get; set; }
		/// <summary>The state of a document; empty for a job (see StepId).</summary>
		public required string State { get; set; }
		/// <summary>A JobStep id (jobs only).</summary>
		public short? StepId { get; set; }
		public short? ContextId { get; set; }
		public bool HasSalesQuote { get; set; }
	}

	public class CompanyWorkPageDto
	{
		public required List<CompanyWorkRowDto> Items { get; set; }
		/// <summary>The rows of the chosen type chip, on all pages.</summary>
		public required int Total { get; set; }
		public required int Quotes { get; set; }
		public required int Orders { get; set; }
		public required int Jobs { get; set; }
		public required int Invoices { get; set; }
	}

	public class CompanyLedgerLineDto
	{
		public required DateOnly Date { get; set; }
		public required string Description { get; set; }
		public required int InvoiceId { get; set; }
		public required decimal Debit { get; set; }
		public required decimal Credit { get; set; }
		public required decimal Balance { get; set; }
	}

	public class CompanyLedgerDto
	{
		/// <summary>Newest first.</summary>
		public required List<CompanyLedgerLineDto> Items { get; set; }
		public required int Total { get; set; }
		/// <summary>The current balance.</summary>
		public required decimal Balance { get; set; }
	}

	public class CompanyJobDto
	{
		public required int Id { get; set; }
		public required int Number { get; set; }
		public required string Title { get; set; }
		public required short StepId { get; set; }
		public required DateOnly PlannedDate { get; set; }
		public TimeOnly? PlannedTime { get; set; }
		public required bool Overdue { get; set; }
	}

	public class CompanyScheduleDto
	{
		public required List<CompanyJobDto> Items { get; set; }
		public required int Total { get; set; }
		public required int All { get; set; }
		public required int Overdue { get; set; }
		public required int Upcoming { get; set; }
		public required int Completed { get; set; }
	}

	/// <summary>The last time a product was on a document of the customer, with that price.</summary>
	public class CompanyPriceRefDto
	{
		public required int DocumentId { get; set; }
		public required string Number { get; set; }
		public required DateOnly Date { get; set; }
		public required decimal Price { get; set; }
		public required short ContextId { get; set; }
		public bool HasSalesQuote { get; set; }
	}

	public class CompanyPriceDto
	{
		public required int ProductId { get; set; }
		public required string Name { get; set; }
		public required string Sku { get; set; }
		/// <summary>Null when the product has no list price.</summary>
		public decimal? ListPrice { get; set; }
		public CompanyPriceRefDto? Quoted { get; set; }
		public CompanyPriceRefDto? Invoiced { get; set; }
	}

	public class CompanyPricingDto
	{
		public required List<CompanyPriceDto> Items { get; set; }
		public required int Total { get; set; }
	}
}
