namespace api_server.BillingManagement
{
	// The catalog page's bodies. Cost and CheckNote exist only here: no other endpoint returns them.

	public class CatalogDto
	{
		public required List<CatalogSectionDto> Sections { get; set; }
		public required List<CatalogItemDto> Items { get; set; }
	}

	public class CatalogSectionDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		/// <summary>Send it back when the list is saved.</summary>
		public required string Version { get; set; }
	}

	/// <summary>A price from a number of units up to the next row.</summary>
	public class CatalogVolumePriceDto
	{
		public int FromQty { get; set; }
		public decimal Price { get; set; }
	}

	public class CatalogItemDto
	{
		public required int Id { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required short CategoryId { get; set; }
		public required string Unit { get; set; }
		/// <summary>0 while PriceNotSet.</summary>
		public required decimal Price { get; set; }
		public required bool PriceNotSet { get; set; }
		public required bool IsActive { get; set; }
		public int? VendorCompanyId { get; set; }
		public string? VendorName { get; set; }
		public int? SectionId { get; set; }
		public string? Group { get; set; }
		public string? PartNumber { get; set; }
		public decimal? Cost { get; set; }
		public required bool Taxable { get; set; }
		public short? DeliveryId { get; set; }
		public string? SupplierPartNumber { get; set; }
		public int? RequiredProductId { get; set; }
		public required int StartDays { get; set; }
		public int? AgreementMonths { get; set; }
		public string? CheckNote { get; set; }
		/// <summary>The volume rows this page edits; empty when OtherTiers is filled.</summary>
		public required List<CatalogVolumePriceDto> VolumePrices { get; set; }
		/// <summary>Tiers made on the Billing page that are not volume rows: shown read-only and left as they are.</summary>
		public required List<ProductTierDto> OtherTiers { get; set; }
		/// <summary>The product's version, the same as on the Billing page.</summary>
		public required string Version { get; set; }
	}

	public class CatalogItemWriteDto
	{
		/// <summary>On create only: 1 Subscription, 2 Hardware, 3 Service, 5 Fee. A saved item keeps its category.</summary>
		public short CategoryId { get; set; }
		public string? Name { get; set; }
		public string? Description { get; set; }
		public string? Unit { get; set; }
		public decimal? Price { get; set; }
		public bool PriceNotSet { get; set; }
		public int? VendorCompanyId { get; set; }
		public int? SectionId { get; set; }
		public string? Group { get; set; }
		public string? PartNumber { get; set; }
		public decimal? Cost { get; set; }
		public bool Taxable { get; set; }
		public short? DeliveryId { get; set; }
		public string? SupplierPartNumber { get; set; }
		public int? RequiredProductId { get; set; }
		public int? StartDays { get; set; }
		public int? AgreementMonths { get; set; }
		/// <summary>Ignored while the item has other tiers.</summary>
		public List<CatalogVolumePriceDto>? VolumePrices { get; set; }
		/// <summary>The person says the warnings are fine: the "To check" note is cleared.</summary>
		public bool ChecksOk { get; set; }
		/// <summary>On change only: the Version the fields were filled from.</summary>
		public string? Version { get; set; }
	}

	public class CatalogActiveDto
	{
		public bool IsActive { get; set; }
		public string? Version { get; set; }
	}

	public class CatalogSectionSaveRowDto
	{
		/// <summary>Null for a new section.</summary>
		public int? Id { get; set; }
		public string? Version { get; set; }
		public string? Name { get; set; }
		public string? Description { get; set; }
	}

	public class CatalogSectionRefDto
	{
		public int Id { get; set; }
		public string? Version { get; set; }
	}

	/// <summary>The whole list in its new order, and the sections taken out of it.</summary>
	public class CatalogSectionsSaveDto
	{
		public List<CatalogSectionSaveRowDto>? Sections { get; set; }
		public List<CatalogSectionRefDto>? Removed { get; set; }
	}

	public class CatalogPriceChangeDto
	{
		public required DateTime Date { get; set; }
		public string? UserName { get; set; }
		/// <summary>Null for the item's own price.</summary>
		public short? PricingUnitId { get; set; }
		public int? FromQty { get; set; }
		public decimal? OldPrice { get; set; }
		public decimal? NewPrice { get; set; }
	}

	public class CatalogPriceHistoryDto
	{
		public required int Total { get; set; }
		/// <summary>The latest first, at most 50.</summary>
		public required List<CatalogPriceChangeDto> Changes { get; set; }
	}
}
