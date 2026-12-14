namespace api_server.AccountManagement
{
	/// <summary>One page of the book with the counts of the whole book.</summary>
	public class CompanyAccountListDto
	{
		public required List<CompanyAccountDto> Items { get; set; }
		/// <summary>Rows that match the search and the status filter (for the pager).</summary>
		public required int TotalMatching { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
		public required CompanyAccountCountsDto Counts { get; set; }
	}
}
