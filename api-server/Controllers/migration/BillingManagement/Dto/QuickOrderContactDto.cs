namespace api_server.BillingManagement
{
	/// <summary>The caller, to prefill the form.</summary>
	public class QuickOrderContactDto
	{
		public required string Name { get; set; }
		public string? Email { get; set; }
		public string? Phone { get; set; }
	}
}
