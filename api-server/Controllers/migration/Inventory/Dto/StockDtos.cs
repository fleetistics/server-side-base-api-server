namespace api_server.Inventory
{
	public sealed class StockRowDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		public short TypeId { get; set; }
		public string? Description { get; set; }
		public string PartNumber { get; set; } = default!;
		public decimal UnitCost { get; set; }
		public int? Quantity { get; set; }
		public decimal? Value { get; set; }
		public string? LocationName { get; set; }
		public string? OrgUnitName { get; set; }
		public short StatusId { get; set; }
		public short StateId { get; set; }
		public bool NeedsAttention { get; set; }
		public bool IsArchived { get; set; }
		public bool HasPicture { get; set; }
	}

	public sealed class StockPageDto
	{
		public required List<StockRowDto> Items { get; set; }
		public int Total { get; set; }
		/// <summary>Every item of the company that is not archived, without the filters.</summary>
		public int All { get; set; }
	}

	public sealed class StockSummaryDto
	{
		public int Items { get; set; }
		public long UnitsOnHand { get; set; }
		public decimal InventoryValue { get; set; }
		public int NeedsAttention { get; set; }
	}

	public sealed class StockFileDto
	{
		public short KindId { get; set; }
		public string Name { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
		public DateTime CreationDate { get; set; }
	}

	public sealed class StockItemDto
	{
		public int Id { get; set; }
		public int? ProductId { get; set; }
		public string Name { get; set; } = default!;
		public string PartNumber { get; set; } = default!;
		public string? Description { get; set; }
		public short TypeId { get; set; }
		public decimal UnitCost { get; set; }
		public int? Quantity { get; set; }
		public int? LocationId { get; set; }
		public string? LocationName { get; set; }
		public int? OrgUnitId { get; set; }
		public string? OrgUnitName { get; set; }
		public short StatusId { get; set; }
		public short StateId { get; set; }
		public int? VendorCompanyId { get; set; }
		public string? VendorName { get; set; }
		public int? ReorderPoint { get; set; }
		public int MinOrder { get; set; }
		public int BundleQuantity { get; set; }
		public decimal? BundlePrice { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime? ArchivedDate { get; set; }
		public int Version { get; set; }
		public required List<StockFileDto> Files { get; set; }
	}

	public class StockItemFieldsDto
	{
		/// <summary>Own items only.</summary>
		public string? Name { get; set; }
		public string? Description { get; set; }
		/// <summary>1 product, 2 service, 3 equipment. Own items only.</summary>
		public short TypeId { get; set; }
		public decimal UnitCost { get; set; }
		public int? LocationId { get; set; }
		public int? OrgUnitId { get; set; }
		public short StatusId { get; set; }
		public short StateId { get; set; }
		public int? VendorCompanyId { get; set; }
		public int? ReorderPoint { get; set; }
		public int MinOrder { get; set; }
		public int BundleQuantity { get; set; }
		public decimal? BundlePrice { get; set; }
	}

	public sealed class CreateStockItemDto : StockItemFieldsDto
	{
		/// <summary>A catalog product; without it the item is the company's own.</summary>
		public int? ProductId { get; set; }
		/// <summary>Own items only. Empty: PART-(item id).</summary>
		public string? PartNumber { get; set; }
		/// <summary>The first quantity; not used for a service.</summary>
		public int? Quantity { get; set; }
	}

	public sealed class UpdateStockItemDto : StockItemFieldsDto
	{
		public int Version { get; set; }
	}

	public sealed class StockVersionDto
	{
		public int Version { get; set; }
	}

	public sealed class CreateStockItemResultDto
	{
		public int Id { get; set; }
	}

	public sealed class AdjustStockDto
	{
		/// <summary>2 return (adds), 3 spoilage, 4 out of service, 5 slippage (remove).</summary>
		public short TypeId { get; set; }
		public int Quantity { get; set; }
		public string? Note { get; set; }
	}

	public sealed class AdjustStockResultDto
	{
		public int Quantity { get; set; }
	}

	public sealed class StockMovementDto
	{
		public int Id { get; set; }
		public int ItemId { get; set; }
		public string ItemName { get; set; } = default!;
		public int Change { get; set; }
		public int Before { get; set; }
		public int After { get; set; }
		public short TypeId { get; set; }
		public string Source { get; set; } = default!;
		public string? Reference { get; set; }
		public string? Note { get; set; }
		public string By { get; set; } = default!;
		public DateTime Date { get; set; }
	}

	public sealed class StockMovementPageDto
	{
		public required List<StockMovementDto> Items { get; set; }
		public int Total { get; set; }
	}

	public sealed class StockProductOptionDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		public string Sku { get; set; } = default!;
		public bool IsPhysical { get; set; }
	}

	public sealed class StockVendorOptionDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
	}

	public sealed class StockLocationDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
	}

	public sealed class SaveStockLocationDto
	{
		public string? Name { get; set; }
	}

	public sealed class StockFleetAssetDto
	{
		public int Id { get; set; }
		public string Code { get; set; } = default!;
		public short? Year { get; set; }
		public string? Make { get; set; }
		public string? Model { get; set; }
		public short TypeId { get; set; }
		public short StatusId { get; set; }
		public string? OrgUnitName { get; set; }
		public decimal? Cost { get; set; }
	}

	public sealed class StockFleetAssetPageDto
	{
		public required List<StockFleetAssetDto> Items { get; set; }
		public int Total { get; set; }
	}
}
