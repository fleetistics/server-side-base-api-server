namespace api_server.AccountManagement
{
	/// <summary>Counts over the caller's whole book, independent of the search and the tab. Total = Active + AtRisk + Suspended + Archived.</summary>
	public class CompanyAccountCountsDto
	{
		public required int Total { get; set; }
		public required int Active { get; set; }
		public required int AtRisk { get; set; }
		public required int Suspended { get; set; }
		public required int Archived { get; set; }
	}
}
