namespace api_server.BillingManagement
{
	/// <summary>One product of the caller's company with its tiers (ordered by pricing unit, then FromQty).</summary>
	public class ProductDto
	{
		public required int Id { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required short CategoryId { get; set; }
		public required decimal Price { get; set; }
		/// <summary>The price is not known yet (Price is 0): the product cannot be quoted or ordered.</summary>
		public required bool PriceNotSet { get; set; }
		public required string Unit { get; set; }
		public required bool IsActive { get; set; }
		public required short ServiceLevelId { get; set; }
		public required int MaxLicenses { get; set; }
		public int? VendorCompanyId { get; set; }
		/// <summary>The vendor company's current name.</summary>
		public string? VendorName { get; set; }
		public string? VendorContact { get; set; }
		public string? VendorPhone { get; set; }
		public required List<ProductTierDto> Tiers { get; set; }
		/// <summary>The exact version of the row: the UTC LatestUpdate as .NET ticks (100 ns units since 0001-01-01), written as a decimal string. Send it back unchanged on update; any difference means someone else saved first (409 ProductChanged).</summary>
		public required string Version { get; set; }
		/// <summary>The quantity in stock; null when the company has no stock item of the product.</summary>
		public int? OnHand { get; set; }
	}
}
