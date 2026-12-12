namespace api_server.AccountManagement
{
	/// <summary>The new book row and what happened to the owner → account contact link.</summary>
	public class CompanyAccountAddedDto
	{
		public required CompanyAccountDto Account { get; set; }
		/// <summary>True when this Add created the link in the caller's Contacts.</summary>
		public required bool ContactLinkCreated { get; set; }
		/// <summary>created, already-yours (already a contact of the caller) or other-company (a contact of another company).</summary>
		public required string ContactLink { get; set; }
	}
}
