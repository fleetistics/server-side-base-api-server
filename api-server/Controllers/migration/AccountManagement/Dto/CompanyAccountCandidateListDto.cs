namespace api_server.AccountManagement
{
	public class CompanyAccountCandidateListDto
	{
		public required List<CompanyAccountCandidateDto> Items { get; set; }
		/// <summary>True when more companies match than Items holds (the portal prints "refine the search").</summary>
		public required bool HasMore { get; set; }
	}
}
