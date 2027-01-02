namespace api_server.Jobs
{
	public sealed class JobQuoteRowDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public int? JobId { get; set; }
		public int? JobNumber { get; set; }
		public string ContactName { get; set; } = default!;
		public string CompanyName { get; set; } = default!;
		public string? Item { get; set; }
		public decimal Total { get; set; }
		/// <summary>1 draft, 2 sent, 3 accepted, 4 declined.</summary>
		public short StatusId { get; set; }
		/// <summary>Sent and past its expiry date.</summary>
		public bool IsExpired { get; set; }
		public DateOnly ExpiryDate { get; set; }
	}

	public sealed class JobQuotePageDto
	{
		public required List<JobQuoteRowDto> Items { get; set; }
		public int Total { get; set; }
		/// <summary>Every job quote of the company, without the filter and search.</summary>
		public int All { get; set; }
	}

	public sealed class JobQuoteSummaryDto
	{
		public int All { get; set; }
		public int Draft { get; set; }
		public int Sent { get; set; }
		public int Accepted { get; set; }
		public int Declined { get; set; }
		/// <summary>Of <see cref="Sent"/>: past their expiry date.</summary>
		public int ExpiredSent { get; set; }
		/// <summary>Draft and sent.</summary>
		public decimal OpenValue { get; set; }
		public decimal SentValue { get; set; }
		public decimal AcceptedValue { get; set; }
		/// <summary>Accepted of accepted and declined, in whole percent.</summary>
		public int AcceptRate { get; set; }
	}

	public sealed class JobQuoteSettingsDto
	{
		/// <summary>Percent; 0 for a tax-exempt buyer.</summary>
		public decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public bool IsTaxRateSet { get; set; }
		public bool IsExempt { get; set; }
		public DateOnly Today { get; set; }
	}

	public sealed class JobQuoteJobDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public string Title { get; set; } = default!;
		public short StepId { get; set; }
		public string? Item { get; set; }
	}

	public sealed class JobQuoteProductDto
	{
		public int Id { get; set; }
		public string Sku { get; set; } = default!;
		public string Name { get; set; } = default!;
		public string? Description { get; set; }
		public string Unit { get; set; } = default!;
		public decimal Price { get; set; }
	}

	public sealed class JobQuoteLinkDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public short StatusId { get; set; }
	}

	public sealed class JobQuoteLineDto
	{
		public int? ProductId { get; set; }
		public string Sku { get; set; } = default!;
		public string Text { get; set; } = default!;
		public string? Description { get; set; }
		public decimal Quantity { get; set; }
		public decimal UnitPrice { get; set; }
		public decimal Amount { get; set; }
	}

	public sealed class JobQuoteDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public short StatusId { get; set; }
		public bool IsExpired { get; set; }
		public string Title { get; set; } = default!;
		public string? Item { get; set; }
		public int ContactUserId { get; set; }
		public string ContactName { get; set; } = default!;
		public string CompanyName { get; set; } = default!;
		/// <summary>As they are now and only when the user may see the contact.</summary>
		public string? Phone { get; set; }
		public string? Email { get; set; }
		public int? JobId { get; set; }
		public int? JobNumber { get; set; }
		public string? JobTitle { get; set; }
		public short? JobStepId { get; set; }
		/// <summary>The job has lines, which accepting replaces.</summary>
		public bool JobHasLines { get; set; }
		public int? RequestId { get; set; }
		public int? RequestNumber { get; set; }
		public DateOnly IssueDate { get; set; }
		public DateOnly ExpiryDate { get; set; }
		public DateOnly Today { get; set; }
		public string SellerName { get; set; } = default!;
		public decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public decimal Subtotal { get; set; }
		public decimal TaxAmount { get; set; }
		public decimal Total { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		public required List<JobQuoteLineDto> Lines { get; set; }
		/// <summary>Types: 1 created, 2 edited, 3 sent, 4 new expiry date, 5 accepted, 6 declined.</summary>
		public required List<JobHistoryDto> History { get; set; }
		public long Version { get; set; }
	}

	public sealed class CreatedJobQuoteDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
	}

	public sealed class JobQuoteLineInDto
	{
		public int? ProductId { get; set; }
		public string? Text { get; set; }
		public string? Description { get; set; }
		public decimal Quantity { get; set; }
		public decimal UnitPrice { get; set; }
	}

	public class SaveJobQuoteDto
	{
		public int ContactUserId { get; set; }
		public int? JobId { get; set; }
		/// <summary>Empty: the job's title, else the first line's text.</summary>
		public string? Title { get; set; }
		public string? Item { get; set; }
		public DateOnly? ExpiryDate { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		public List<JobQuoteLineInDto>? Lines { get; set; }
	}

	public sealed class UpdateJobQuoteDto : SaveJobQuoteDto
	{
		public long Version { get; set; }
	}

	public sealed class JobQuoteStepDto
	{
		public long Version { get; set; }
	}

	public sealed class JobQuoteExpiryDto
	{
		public long Version { get; set; }
		public DateOnly? ExpiryDate { get; set; }
	}

	public sealed class DeclineJobQuoteDto
	{
		public long Version { get; set; }
		/// <summary>Also cancel the linked job, when it is still at Request or Quote.</summary>
		public bool CancelJob { get; set; }
	}
}
