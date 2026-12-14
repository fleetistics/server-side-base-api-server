using System.ComponentModel.DataAnnotations;

namespace api_server.AccountManagement
{
	/// <summary>Query of the accounts list. Search is trimmed (at most 100); status is all (default), active, at-risk or suspended (lower case); page from 1; pageSize 1..100 (default 25).</summary>
	public class CompanyAccountListQuery
	{
		[MaxLength(CompanyAccountRules.MaxSearch)]
		public string? Search { get; set; }

		[AllowedValues(null, CompanyAccountRules.FilterAll, CompanyAccountRules.FilterActive, CompanyAccountRules.FilterAtRisk, CompanyAccountRules.FilterSuspended)]
		public string? Status { get; set; }

		[Range(1, int.MaxValue)]
		public int Page { get; set; } = 1;

		[Range(1, CompanyAccountRules.MaxPageSize)]
		public int PageSize { get; set; } = CompanyAccountRules.DefaultPageSize;

		/// <summary>True: name descending.</summary>
		public bool Descending { get; set; }
	}
}
