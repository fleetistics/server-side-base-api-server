using api_server.Jobs;

namespace api_server.SalesManagement
{
	public sealed class SalesQuoteListQuery
	{
		/// <summary>open (draft and sent, not expired), draft, sent, awaiting (sent, not expired), expired, accepted, declined; anything else is all.</summary>
		public string? Status { get; set; }
		/// <summary>Number, customer, contact or opportunity.</summary>
		public string? Search { get; set; }
		/// <summary>date (default), number, customer, total, expiry.</summary>
		public string? Sort { get; set; }
		public bool Descending { get; set; } = true;
		public int Page { get; set; } = 1;
	}

	public sealed class SalesQuoteRowDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public string CompanyName { get; set; } = default!;
		public string ContactName { get; set; } = default!;
		public string? OpportunityName { get; set; }
		public string OwnerName { get; set; } = default!;
		public decimal Total { get; set; }
		/// <summary>1 draft, 2 sent, 3 accepted, 4 declined.</summary>
		public short StatusId { get; set; }
		/// <summary>Sent and past its expiry date.</summary>
		public bool IsExpired { get; set; }
		public DateOnly IssueDate { get; set; }
		public DateOnly ExpiryDate { get; set; }
	}

	public sealed class SalesQuotePageDto
	{
		public required List<SalesQuoteRowDto> Items { get; set; }
		public int Total { get; set; }
		public int PageSize { get; set; }
		/// <summary>Every Sales quote the user sees, without the filter and search.</summary>
		public int All { get; set; }
	}

	/// <summary>The figures of the Sales quotes the user sees.</summary>
	public sealed class SalesQuoteSummaryDto
	{
		public int All { get; set; }
		/// <summary>Draft and sent, not expired.</summary>
		public int Open { get; set; }
		public decimal OpenValue { get; set; }
		/// <summary>Sent and not expired.</summary>
		public int Awaiting { get; set; }
		public decimal AwaitingValue { get; set; }
		public int Sent { get; set; }
		public decimal SentValue { get; set; }
		public int Accepted { get; set; }
		public decimal AcceptedValue { get; set; }
		public int Declined { get; set; }
		/// <summary>Accepted of accepted and declined, in whole percent.</summary>
		public int AcceptRate { get; set; }
	}

	public sealed class SalesOptionDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
	}

	/// <summary>What the quote builder needs; without a customer only the date and the tax rate are filled.</summary>
	public sealed class SalesQuoteSettingsDto
	{
		public DateOnly Today { get; set; }
		/// <summary>Percent; 0 for a tax-exempt customer.</summary>
		public decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public bool IsTaxRateSet { get; set; }
		public bool IsExempt { get; set; }
		/// <summary>The customer's people in the caller's Contacts.</summary>
		public required List<SalesOptionDto> Contacts { get; set; }
		/// <summary>The active members who see the customer.</summary>
		public required List<SalesOptionDto> Owners { get; set; }
		/// <summary>The customer's opportunities.</summary>
		public required List<SalesOptionDto> Opportunities { get; set; }
	}

	public sealed class SalesQuoteDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public short StatusId { get; set; }
		public bool IsExpired { get; set; }
		public int CompanyId { get; set; }
		public string CompanyName { get; set; } = default!;
		public int ContactUserId { get; set; }
		public string ContactName { get; set; } = default!;
		/// <summary>As they are now and only when the user may see the contact.</summary>
		public string? Phone { get; set; }
		public string? Email { get; set; }
		public int OwnerUserId { get; set; }
		public string OwnerName { get; set; } = default!;
		public int? OpportunityId { get; set; }
		public string? OpportunityName { get; set; }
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
		/// <summary>The invoice Accept made.</summary>
		public int? InvoiceId { get; set; }
		public string? InvoiceNumber { get; set; }
		/// <summary>Why the invoice is still a draft; null when there is nothing to say.</summary>
		public string? InvoiceDraftReason { get; set; }
		/// <summary>The quote carries no tax and the seller charges by state: Accept works the tax out for the invoice.</summary>
		public bool TaxAtAccept { get; set; }
		public long Version { get; set; }
	}

	public class SaveSalesQuoteDto
	{
		public int CompanyId { get; set; }
		public int ContactUserId { get; set; }
		public int OwnerUserId { get; set; }
		public int? OpportunityId { get; set; }
		/// <summary>Default: 30 days after the issue date.</summary>
		public DateOnly? ExpiryDate { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		public List<JobQuoteLineInDto>? Lines { get; set; }
	}

	public sealed class UpdateSalesQuoteDto : SaveSalesQuoteDto
	{
		public long Version { get; set; }
	}

	public sealed class SalesQuoteStepDto
	{
		public long Version { get; set; }
	}

	public sealed class SalesQuoteExpiryDto
	{
		public long Version { get; set; }
		public DateOnly? ExpiryDate { get; set; }
	}
}
