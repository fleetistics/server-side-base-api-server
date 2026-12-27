namespace api_server.AccountManagement
{
	/// <summary>The billing settings of one account of the caller's book, with the token for a stale-save check.</summary>
	public class AccountBillingSettingsDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		public required bool TaxExempt { get; set; }
		public required decimal DiscountPercent { get; set; }
		public required short PaymentTermId { get; set; }
		public required List<api_server.BillingManagement.OrderLookupItemDto> PaymentTerms { get; set; }
		/// <summary>Unix microseconds of the row's LatestUpdate; send it back unchanged.</summary>
		public required long Version { get; set; }
		/// <summary>The account company's own billing contact, read only; not part of the PUT or of Version. Null when it has none.</summary>
		public api_server.BillingManagement.BuyerContactFieldsDto? BillingContact { get; set; }
	}
}
