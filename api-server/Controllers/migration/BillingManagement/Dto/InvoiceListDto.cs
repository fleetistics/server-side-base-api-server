namespace api_server.BillingManagement
{
	public class InvoiceListDto
	{
		public required List<InvoiceListItemDto> Items { get; set; }
		public required int TotalMatching { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
		public required InvoiceSummaryDto Summary { get; set; }
		/// <summary>Figures over the rows matching every filter, before paging (item 16). <c>Summary</c> stays the whole book.</summary>
		public required InvoiceFilteredSummaryDto Filtered { get; set; }
		/// <summary>The figures of the rows matching every filter but the status.</summary>
		public required InvoiceFilteredSummaryDto BeforeStatus { get; set; }
		public required DateOnly Today { get; set; }
	}
}
