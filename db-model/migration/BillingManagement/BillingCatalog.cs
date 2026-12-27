namespace db_model.BillingManagement
{
	/// <summary>A section of a seller company's catalog. The list is saved as a whole; a section with items is never removed.</summary>
	public class BillingCatalogSection
	{
		public int Id { get; set; }
		/// <summary>The owning (selling) company. Every query filters by it.</summary>
		public int SellerCompanyId { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>Null when empty.</summary>
		public string? Description { get; set; }
		public int Position { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>
	/// What the catalog page keeps about a <see cref="Product"/> beyond the product itself, at most one row per product. A product without it has no section, a price, no cost
	/// and starts billing after <see cref="CatalogLimits.DefaultStartDays"/> days. Written only under the product's row lock. Cost and CheckNote never leave the catalog endpoints.
	/// </summary>
	public class BillingProductDetail
	{
		public int Id { get; set; }
		public int ProductId { get; set; }
		public int? SectionId { get; set; }
		public string? Group { get; set; }
		public string? PartNumber { get; set; }
		public decimal? Cost { get; set; }
		/// <summary>True while the product's price is not known; its Price is then 0 and it cannot be quoted or ordered.</summary>
		public bool PriceNotSet { get; set; }
		public bool Taxable { get; set; }
		/// <summary>Hardware only: <see cref="CatalogDelivery"/>.</summary>
		public short? DeliveryId { get; set; }
		public string? SupplierPartNumber { get; set; }
		/// <summary>Hardware only: the subscription it needs.</summary>
		public int? RequiredProductId { get; set; }
		/// <summary>Subscriptions: days after delivery until billing starts.</summary>
		public int StartDays { get; set; }
		public int? AgreementMonths { get; set; }
		/// <summary>Not null = "To check".</summary>
		public string? CheckNote { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One changed price of a product: its own price (PricingUnitId and FromQty null) or one quantity row. Never changed or deleted.</summary>
	public class BillingProductPriceChange
	{
		public int Id { get; set; }
		public int ProductId { get; set; }
		public short? PricingUnitId { get; set; }
		public int? FromQty { get; set; }
		/// <summary>Null = there was no price, or no such row.</summary>
		public decimal? OldPrice { get; set; }
		/// <summary>Null = there is no price now, or the row is gone.</summary>
		public decimal? NewPrice { get; set; }
		public int UserId { get; set; }
		/// <summary>UTC.</summary>
		public DateTime Date { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Where a hardware item comes from.</summary>
	public static class CatalogDelivery
	{
		public const short OwnStock = 1;
		public const short Supplier = 2;
	}

	/// <summary>Text lengths, counts and ranges of the catalog tables.</summary>
	public static class CatalogLimits
	{
		public const int SectionName = 60;
		public const int SectionDescription = 200;
		public const int MaxSections = 100;
		public const int Group = 60;
		public const int PartNumber = 60;
		public const int CheckNote = 500;
		public const int MaxStartDays = 90;
		public const int DefaultStartDays = 14;
		public const int MaxAgreementMonths = 120;
	}
}
