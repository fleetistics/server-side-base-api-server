namespace db_model.Inventory
{
	public static class CheckoutLimits
	{
		public const int AssemblyName = 200;
		/// <summary>A kit code, which is at least as long as the longest SKU.</summary>
		public const int Code = 40;
		public const int PersonName = 200;
		public const int AssetJob = 100;
		public const int Note = 500;
		public const int Parts = 100;
		/// <summary>Units of one part: per kit, and in one check-out.</summary>
		public const int PartUnits = 1_000_000;
	}

	/// <summary>A kit: items that go out together. One that was ever checked out is archived, not deleted.</summary>
	public class StockAssembly
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>Upper case. Unique per company among the kits that are not archived.</summary>
		public string Code { get; set; } = default!;
		public int? LocationId { get; set; }
		public int? OrgUnitId { get; set; }
		public string? Note { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime? ArchivedDate { get; set; }
		/// <summary>Raised by every change, so that a check-out takes the parts that were shown.</summary>
		public int Version { get; set; }
	}

	public class StockAssemblyPart
	{
		public int AssemblyId { get; set; }
		public int ItemId { get; set; }
		/// <summary>Units in one kit.</summary>
		public int Quantity { get; set; }
	}

	/// <summary>Units of an item, or kits, that a person has or had. Name, code and person are copies taken at the check-out.</summary>
	public class StockCheckout
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Set for a single item; otherwise <see cref="AssemblyId"/> is.</summary>
		public int? ItemId { get; set; }
		public int? AssemblyId { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>The part number or the kit code.</summary>
		public string Code { get; set; } = default!;
		public int Quantity { get; set; }
		public int PersonUserId { get; set; }
		public string PersonName { get; set; } = default!;
		public DateOnly OutDate { get; set; }
		public DateOnly DueDate { get; set; }
		public string? AssetJob { get; set; }
		public string? Note { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>This and the three below are all empty while it is out, and all set once it is back.</summary>
		public DateOnly? ReturnedDate { get; set; }
		/// <summary>A <see cref="StockItemState"/>.</summary>
		public short? ReturnStateId { get; set; }
		public int? ReturnedByUserId { get; set; }
		public DateTime? ReturnRecordedDate { get; set; }
	}

	/// <summary>What one unit (or kit) of a check-out consists of. A single item has one row with 1.</summary>
	public class StockCheckoutPart
	{
		public int CheckoutId { get; set; }
		public int ItemId { get; set; }
		public int Quantity { get; set; }
	}
}
