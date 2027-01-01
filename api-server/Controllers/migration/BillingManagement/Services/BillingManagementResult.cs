namespace api_server.BillingManagement
{
	/// <summary>What a write of the product catalog answered. The controller maps each one to its status and code.</summary>
	public enum BillingManagementOutcome
	{
		Done,
		/// <summary>The caller's company is the public company (a user with no company). 400 <c>NoCompany</c>.</summary>
		NoCompany,
		/// <summary>There is no such product in the caller's company. 404 <c>ProductNotFound</c>.</summary>
		ProductNotFound,
		/// <summary>The vendor is not a Vendor-type contact company the caller can see (a vendor private to another user counts as missing). 400 <c>VendorNotFound</c>, field VendorCompanyId.</summary>
		VendorNotFound,
		/// <summary>The company already has a product with that SKU (case-insensitive). 409 <c>SkuTaken</c>, field Sku.</summary>
		SkuTaken,
		/// <summary>The product changed since the client loaded it (its LatestUpdate differs), or between the load and the save. 409 <c>ProductChanged</c>.</summary>
		ProductChanged,
		/// <summary>An update carries another SKU; a SKU cannot be changed. 400 <c>SkuPermanent</c>, field Sku.</summary>
		SkuPermanent,
	}

	public sealed record BillingManagementResult<T>(BillingManagementOutcome Outcome, T? Value = default)
	{
		public static BillingManagementResult<T> Ok(T value) => new(BillingManagementOutcome.Done, value);
		public static BillingManagementResult<T> Fail(BillingManagementOutcome outcome) => new(outcome);
	}
}
