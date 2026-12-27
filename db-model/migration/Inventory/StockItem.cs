namespace db_model.Inventory
{
	/// <summary>The type of a <see cref="StockItem"/>. A service has no quantity.</summary>
	public static class StockItemType
	{
		public const short Product = 1;
		public const short Service = 2;
		public const short Equipment = 3;
	}

	public static class StockItemStatus
	{
		public const short InStock = 1;
		public const short OnOrder = 2;
		public const short OnBackorder = 3;
		public const short OnRental = 4;
		public const short InField = 5;
	}

	public static class StockItemState
	{
		public const short NotApplicable = 1;
		public const short Operational = 2;
		public const short OutOfService = 3;
		public const short EndOfLife = 4;
	}

	/// <summary>Why a quantity changed. Later routes add types.</summary>
	public static class StockMovementType
	{
		public const short Opening = 1;
		public const short Return = 2;
		public const short Spoilage = 3;
		public const short OutOfService = 4;
		public const short Slippage = 5;
		public const short CheckOut = 6;
		public const short CheckIn = 7;
		public const short Order = 8;
	}

	public static class StockItemFileKind
	{
		public const short Picture = 1;
		public const short Specification = 2;
	}

	public static class StockLimits
	{
		public const int LocationName = 100;
		public const int Name = 200;
		public const int PartNumber = 40;
		public const int Description = 1000;
		public const int Source = 60;
		public const int Reference = 60;
		public const int Note = 500;
		public const int AdjustQuantity = 1_000_000;
		public const int Quantity = 100_000_000;
		public const int Count = 1_000_000;
		public const int FileName = 200;
		public const long PictureBytes = 2 * 1024 * 1024;
		public const long PdfBytes = 10 * 1024 * 1024;
		public const decimal Money = 9_999_999_999.99m;
	}

	public class StockLocation
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Unique per company without regard to case (an index on the lower-case name, made by the migration).</summary>
		public string Name { get; set; } = default!;
		public DateTime CreationDate { get; set; }
	}

	/// <summary>
	/// Either linked to a catalog product (name, part number and description are read from it, the own ones are null) or the company's own.
	/// <see cref="Quantity"/> is changed only by the stock movement service and is null exactly for a service.
	/// </summary>
	public class StockItem
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int? ProductId { get; set; }
		public string? Name { get; set; }
		/// <summary>Upper case. Never changed after the item is made.</summary>
		public string? PartNumber { get; set; }
		public string? Description { get; set; }
		public short TypeId { get; set; }
		public decimal UnitCost { get; set; }
		public int? Quantity { get; set; }
		public int? LocationId { get; set; }
		public int? OrgUnitId { get; set; }
		public short StatusId { get; set; }
		public short StateId { get; set; }
		public int? VendorCompanyId { get; set; }
		public int? ReorderPoint { get; set; }
		public int MinOrder { get; set; }
		public int BundleQuantity { get; set; }
		public decimal? BundlePrice { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime? ArchivedDate { get; set; }
		/// <summary>Raised by an edit, archive and restore, and by a movement only when it changes the state.</summary>
		public int Version { get; set; }
	}

	/// <summary>One change of a quantity. Never changed or removed (the database refuses it).</summary>
	public class StockMovement
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int ItemId { get; set; }
		public int Change { get; set; }
		public int Before { get; set; }
		public int After { get; set; }
		public short TypeId { get; set; }
		public string Source { get; set; } = default!;
		public string? Reference { get; set; }
		public string? Note { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
	}

	/// <summary>The picture or the specification of an item: one of each. The file is in the private folder under <see cref="FileName"/>.</summary>
	public class StockItemFile
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int ItemId { get; set; }
		public short KindId { get; set; }
		public string FileName { get; set; } = default!;
		public string OriginalName { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
	}
}
