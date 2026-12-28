namespace db_model.Inventory
{
	// Purchase orders to vendors. "VendorOrder" in the code: Billing's "PurchaseOrder" is the buyer's view of a customer order.
	public static class VendorOrderStatus
	{
		public const short Pending = 1;
		public const short Issued = 2;
		public const short Received = 3;
		public const short Archived = 4;
		public const short Cancelled = 5;
	}

	public static class VendorOrderShipping
	{
		public static readonly string[] Names = ["Ground", "Expedited (2-day)", "Overnight", "Freight / LTL", "Customer pickup"];
	}

	public static class VendorOrderTerms
	{
		public static readonly string[] Names = ["Net 30", "Net 15", "Due on receipt", "Credit card on file", "Prepaid"];
	}

	public static class VendorOrderEventType
	{
		public const short Created = 1;
		public const short Edited = 2;
		public const short Issued = 3;
		public const short Received = 4;
		public const short ClosedShort = 5;
		public const short Cancelled = 6;
		public const short Archived = 7;
	}

	public static class VendorOrderLimits
	{
		public const int Number = 20;
		public const int PersonName = 200;
		public const int VendorName = 200;
		public const int ShipTo = 300;
		public const int Note = 1000;
		public const int StepNote = 500;
		public const int Lines = 100;
		public const int Quantity = 1_000_000;
		public const decimal Total = 9_999_999_999_999.99m;
	}

	public class VendorOrder
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string Number { get; set; } = default!;
		public int VendorCompanyId { get; set; }
		/// <summary>This and <see cref="RequestedByName"/> are copies: a later change of the vendor or the person changes nothing.</summary>
		public string VendorName { get; set; } = default!;
		public DateOnly OrderDate { get; set; }
		public DateOnly? DeliveryDate { get; set; }
		public string? ShipTo { get; set; }
		public short? ShippingMethodId { get; set; }
		public short? PaymentTermId { get; set; }
		public int RequestedByUserId { get; set; }
		public string RequestedByName { get; set; } = default!;
		public int? OrgUnitId { get; set; }
		public decimal Subtotal { get; set; }
		public decimal ShippingCost { get; set; }
		public decimal TaxAmount { get; set; }
		public decimal Total { get; set; }
		public string? Note { get; set; }
		public short StatusId { get; set; }
		/// <summary>Received although less arrived than was ordered.</summary>
		public bool ClosedShort { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>Raised by every step, so that a step taken on an old view is refused.</summary>
		public int Version { get; set; }
	}

	/// <summary>One item of an order, with the item's values as they were when it was put on it.</summary>
	public class VendorOrderLine
	{
		public int Id { get; set; }
		public int OrderId { get; set; }
		public int ItemId { get; set; }
		public int Position { get; set; }
		public string Name { get; set; } = default!;
		public string PartNumber { get; set; } = default!;
		public int Quantity { get; set; }
		public decimal UnitCost { get; set; }
		public decimal? BundlePrice { get; set; }
		public int BundleQuantity { get; set; }
		public int MinOrder { get; set; }
		public decimal UnitPrice { get; set; }
		public decimal Amount { get; set; }
		/// <summary>This and <see cref="Broken"/> are the sums of the receipts and are written only with one. Broken units are part of the received ones.</summary>
		public int Received { get; set; }
		public int Broken { get; set; }
	}

	public class VendorOrderReceipt
	{
		public int Id { get; set; }
		public int OrderId { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
		public string? Note { get; set; }
	}

	public class VendorOrderReceiptLine
	{
		public int ReceiptId { get; set; }
		public int LineId { get; set; }
		public int Received { get; set; }
		public int Broken { get; set; }
	}

	/// <summary>One step of an order.</summary>
	public class VendorOrderEvent
	{
		public int Id { get; set; }
		public int OrderId { get; set; }
		public short TypeId { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
		public string? Note { get; set; }
		public int? ReceiptId { get; set; }
	}
}
