namespace api_server.BillingManagement
{
	/// <summary>The fields of a company's billing contact. Every one is optional.</summary>
	public class BuyerContactFieldsDto
	{
		public string? Name { get; set; }
		public string? Email { get; set; }
		public string? Phone { get; set; }
		public string? Address { get; set; }
		public string? PurchaseOrderNumber { get; set; }
	}

	/// <summary>The caller's billing contact with the token for a stale-save check and the last change.</summary>
	public class BuyerContactDto : BuyerContactFieldsDto
	{
		/// <summary>0 while nothing is stored.</summary>
		public required long Version { get; set; }
		public string? UpdatedByName { get; set; }
		public DateTime? UpdatedAt { get; set; }
	}

	public class BuyerContactPutDto : BuyerContactFieldsDto
	{
		/// <summary>As read; 0 for the first save.</summary>
		public long Version { get; set; }
	}
}
