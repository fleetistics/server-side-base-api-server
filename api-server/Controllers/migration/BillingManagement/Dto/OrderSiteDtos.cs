namespace api_server.BillingManagement
{
	/// <summary>Delivery and installation details as typed. All optional here; what is required depends on the order.</summary>
	public class SalesSiteDto
	{
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
		public string? ContactName { get; set; }
		public string? ContactPhone { get; set; }
		public DateOnly? InstallDate { get; set; }
		public string? AccessNotes { get; set; }
	}

	public class SavedLocationDto : SalesSiteDto
	{
		public required int Id { get; set; }
		public required bool IsDefault { get; set; }
	}

	public class SalesSitePutDto
	{
		/// <summary>The order's version.</summary>
		public long Version { get; set; }
		public SalesSiteDto? Site { get; set; }
	}

	/// <summary>One step of the signer on the signing window. The time is the one of the customer's device, but for "signed".</summary>
	public sealed record SalesSignStep(string Id, DateTime At);
}
