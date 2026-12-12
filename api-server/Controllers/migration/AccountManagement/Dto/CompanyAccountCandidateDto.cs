namespace api_server.AccountManagement
{
	/// <summary>A company the caller can add to the book.</summary>
	public class CompanyAccountCandidateDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		public required string AccountNumber { get; set; }
	}
}
