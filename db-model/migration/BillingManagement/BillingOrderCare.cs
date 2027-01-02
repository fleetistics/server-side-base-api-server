namespace db_model.BillingManagement
{
	/// <summary>Where a sales order is delivered and who is met there. One row per order; the signed copy keeps what was entered at signing and does not change with this row.</summary>
	public class BillingOrderSite
	{
		public int Id { get; set; }
		public int OrderId { get; set; }
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
		public string? ContactName { get; set; }
		public string? ContactPhone { get; set; }
		public DateOnly? InstallDate { get; set; }
		public string? AccessNotes { get; set; }
		public int UpdatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A delivery location a person saved for themselves in one buyer company; seen by nobody else.</summary>
	public class BillingDeliveryLocation
	{
		public int Id { get; set; }
		public int UserId { get; set; }
		public int BuyerCompanyId { get; set; }
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
		public string? ContactName { get; set; }
		public string? ContactPhone { get; set; }
		public string? AccessNotes { get; set; }
		public bool IsDefault { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A customer asks a seller for a quote. Its state is not stored: closed, else that of the linked quote, else sent.</summary>
	public class BillingQuoteRequest
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		public int BuyerCompanyId { get; set; }
		public int RequestedByUserId { get; set; }
		public string Need { get; set; } = default!;
		public int? Vehicles { get; set; }
		public DateOnly? NeededBy { get; set; }
		/// <summary>The order a "Reorder" repeats.</summary>
		public int? SourceOrderId { get; set; }
		/// <summary>The quote made for it; cleared when that draft is deleted.</summary>
		public int? QuoteId { get; set; }
		public DateTime? ClosedAt { get; set; }
		public int? ClosedByUserId { get; set; }
		/// <summary>Read by the customer.</summary>
		public string? CloseNote { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A product and quantity of a "Reorder". No price: the quote takes today's.</summary>
	public class BillingQuoteRequestItem
	{
		public int Id { get; set; }
		public int RequestId { get; set; }
		public int ProductId { get; set; }
		public string Sku { get; set; } = default!;
		public string Name { get; set; } = default!;
		public decimal Quantity { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One shipment of a sales order, of some or all of its devices.</summary>
	public class BillingShipment
	{
		public int Id { get; set; }
		public int OrderId { get; set; }
		public int SellerCompanyId { get; set; }
		/// <summary>From 1 within the order.</summary>
		public int Number { get; set; }
		public DateOnly ShippedDate { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime? CancelledAt { get; set; }
		public int? CancelledByUserId { get; set; }
		public string? CancelReason { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class BillingShipmentItem
	{
		public int Id { get; set; }
		public int ShipmentId { get; set; }
		/// <summary>The order line.</summary>
		public int LineId { get; set; }
		public decimal Quantity { get; set; }
		/// <summary><see cref="ShipmentSource"/>.</summary>
		public short SourceId { get; set; }
		public string? Supplier { get; set; }
		public string? SupplierPo { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? ExpectedDate { get; set; }
		/// <summary>One per line of text.</summary>
		public string? SerialNumbers { get; set; }
		public string? Imeis { get; set; }
		public DateOnly? DeliveredDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A photo of the packed box; the bytes are in the file folder under <see cref="FileName"/>.</summary>
	public class BillingShipmentPhoto
	{
		public int Id { get; set; }
		public int ShipmentId { get; set; }
		public string FileName { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long Size { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class ShipmentSource
	{
		public const short Stock = 1;
		public const short DropShip = 2;
	}

	public static class OrderCareLimits
	{
		public const int Street = 200;
		public const int City = 100;
		public const int State = 2;
		public const int Zip = 10;
		public const int ContactName = 150;
		public const int ContactPhone = 30;
		public const int AccessNotes = 500;
		public const int SavedLocations = 20;
		public const int SignerTitle = 100;
		public const int UserAgent = 400;
		public const int Need = 1000;
		public const int CloseNote = 500;
		public const int Vehicles = 100000;
		public const int ProductSku = 100;
		public const int ProductName = 200;
		public const int Supplier = 200;
		public const int SupplierPo = 100;
		public const int Serials = 4000;
		public const int CancelReason = 500;
		public const int Photos = 6;
		public const int FileName = 100;
		public const int ContentType = 50;
	}
}
