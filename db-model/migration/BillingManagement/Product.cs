namespace db_model.BillingManagement
{
	/// <summary>A product or service in a seller company's catalog. Never deleted: an inactive product stays listed.</summary>
	public class Product
	{
		public int Id { get; set; }
		/// <summary>The owning (selling) company. Every query filters by it.</summary>
		public int SellerCompanyId { get; set; }
		/// <summary>Trimmed, stored upper-case, 1..40 of letters, digits, '-', '_', '.'. Unique per seller, case-insensitively.</summary>
		public string Sku { get; set; } = default!;
		public string Name { get; set; } = default!;
		/// <summary>Null when empty.</summary>
		public string? Description { get; set; }
		public short CategoryId { get; set; }
		public decimal Price { get; set; }
		/// <summary>"each" when not given.</summary>
		public string Unit { get; set; } = default!;
		public bool IsActive { get; set; }
		public short ServiceLevelId { get; set; }
		/// <summary>1 for the Account service level; 1..10,000 for Per user.</summary>
		public int MaxLicenses { get; set; }
		/// <summary>A Vendor-type contact company of the seller; null = none. Kept even if the vendor is later retyped or archived.</summary>
		public int? VendorCompanyId { get; set; }
		public string? VendorContact { get; set; }
		public string? VendorPhone { get; set; }
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }

		public List<PriceTier> Tiers { get; set; } = [];
	}
}
