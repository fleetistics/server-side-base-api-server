namespace api_server.BillingManagement
{
	public class ShipmentItemDto
	{
		/// <summary>0 for a line shipped before shipments were recorded.</summary>
		public required int Id { get; set; }
		public required int LineId { get; set; }
		public required string Name { get; set; }
		public required string Sku { get; set; }
		public required decimal Quantity { get; set; }
		/// <summary>1 stock, 2 drop-ship. Only the seller gets this, the supplier and the supplier's PO.</summary>
		public short? SourceId { get; set; }
		public string? Supplier { get; set; }
		public string? SupplierPo { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? ExpectedDate { get; set; }
		/// <summary>One per line of text.</summary>
		public string? SerialNumbers { get; set; }
		public string? Imeis { get; set; }
		public DateOnly? DeliveredDate { get; set; }
	}

	public class ShipmentPhotoDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
	}

	public class ShipmentDto
	{
		/// <summary>0 for a line shipped before shipments were recorded.</summary>
		public required int Id { get; set; }
		public required int Number { get; set; }
		public required DateOnly ShippedDate { get; set; }
		/// <summary>The seller's person; not for the customer.</summary>
		public string? ShippedByName { get; set; }
		public DateTime? CancelledAt { get; set; }
		public string? CancelReason { get; set; }
		public required List<ShipmentItemDto> Items { get; set; }
		public required List<ShipmentPhotoDto> Photos { get; set; }
	}

	/// <summary>What one shipment takes of one order line.</summary>
	public class ShipmentItemWriteDto
	{
		public int LineId { get; set; }
		public decimal Quantity { get; set; }
		/// <summary>1 stock, 2 drop-ship.</summary>
		public short SourceId { get; set; }
		public string? Supplier { get; set; }
		public string? SupplierPo { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? ExpectedDate { get; set; }
		public string? SerialNumbers { get; set; }
		public string? Imeis { get; set; }
	}

	public class ShipmentCreateDto : SalesStepDto
	{
		public List<ShipmentItemWriteDto>? Items { get; set; }
	}

	/// <summary>What may be added or corrected after shipping. The source and the quantity stay.</summary>
	public class ShipmentItemPutDto : SalesStepDto
	{
		public string? Supplier { get; set; }
		public string? SupplierPo { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? ExpectedDate { get; set; }
		public string? SerialNumbers { get; set; }
		public string? Imeis { get; set; }
	}

	public class ShipmentCancelDto : SalesStepDto
	{
		public string? Reason { get; set; }
	}
}
