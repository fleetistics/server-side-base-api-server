using System.ComponentModel.DataAnnotations;

namespace api_server.AccountManagement
{
	/// <summary>Query of the add-account picker. Search is trimmed (at most 100, empty = the first companies by name); limit 1..50 (default 20).</summary>
	public class CompanyAccountCandidateQuery
	{
		[MaxLength(CompanyAccountRules.MaxSearch)]
		public string? Search { get; set; }

		[Range(1, CompanyAccountRules.MaxCandidateLimit)]
		public int Limit { get; set; } = CompanyAccountRules.DefaultCandidateLimit;
	}
}
