namespace api_server.Inventory
{
	public sealed class VendorOrderRowDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public string VendorName { get; set; } = default!;
		public string RequestedByName { get; set; } = default!;
		public DateOnly OrderDate { get; set; }
		public DateOnly? DeliveryDate { get; set; }
		public string? OrgUnitName { get; set; }
		public int LineCount { get; set; }
		public long Units { get; set; }
		public long ReceivedUnits { get; set; }
		public decimal Total { get; set; }
		/// <summary>1 pending, 2 issued, 3 received, 4 archived, 5 cancelled.</summary>
		public short StatusId { get; set; }
		public bool ClosedShort { get; set; }
	}

	public sealed class VendorOrderPageDto
	{
		public required List<VendorOrderRowDto> Items { get; set; }
		public int Total { get; set; }
		/// <summary>Every order of the company, without the filters.</summary>
		public int All { get; set; }
	}

	public sealed class VendorOrderSummaryDto
	{
		public int Total { get; set; }
		public int Open { get; set; }
		public int Received { get; set; }
		/// <summary>Without archived and cancelled orders.</summary>
		public decimal TotalValue { get; set; }
	}

	public sealed class VendorOrderLineDto
	{
		public int Id { get; set; }
		public int ItemId { get; set; }
		public string Name { get; set; } = default!;
		public string PartNumber { get; set; } = default!;
		public int Quantity { get; set; }
		public decimal UnitCost { get; set; }
		public decimal? BundlePrice { get; set; }
		public int BundleQuantity { get; set; }
		public int MinOrder { get; set; }
		public decimal UnitPrice { get; set; }
		public decimal Amount { get; set; }
		/// <summary>Broken units are part of the received ones.</summary>
		public int Received { get; set; }
		public int Broken { get; set; }
		public int Open { get; set; }
		/// <summary>The item is a service now: a receipt of it adds nothing to the stock.</summary>
		public bool IsService { get; set; }
	}

	public sealed class VendorOrderReceiptLineDto
	{
		public int LineId { get; set; }
		public string Name { get; set; } = default!;
		public int Received { get; set; }
		public int Broken { get; set; }
	}

	public sealed class VendorOrderReceiptDto
	{
		public int Id { get; set; }
		public DateTime Date { get; set; }
		public string? By { get; set; }
		public string? Note { get; set; }
		public required List<VendorOrderReceiptLineDto> Lines { get; set; }
	}

	public sealed class VendorOrderEventDto
	{
		/// <summary>1 created, 2 edited, 3 issued, 4 received, 5 closed as short, 6 cancelled, 7 archived.</summary>
		public short TypeId { get; set; }
		public DateTime Date { get; set; }
		public string? By { get; set; }
		public string? Note { get; set; }
	}

	public sealed class VendorOrderDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public string CompanyName { get; set; } = default!;
		public int VendorCompanyId { get; set; }
		public string VendorName { get; set; } = default!;
		public DateOnly OrderDate { get; set; }
		public DateOnly? DeliveryDate { get; set; }
		public string? ShipTo { get; set; }
		public short? ShippingMethodId { get; set; }
		public string? ShippingMethodName { get; set; }
		public short? PaymentTermId { get; set; }
		public string? PaymentTermName { get; set; }
		public int RequestedByUserId { get; set; }
		public string RequestedByName { get; set; } = default!;
		public int? OrgUnitId { get; set; }
		public string? OrgUnitName { get; set; }
		public decimal Subtotal { get; set; }
		public decimal ShippingCost { get; set; }
		public decimal TaxAmount { get; set; }
		public decimal Total { get; set; }
		public string? Note { get; set; }
		public short StatusId { get; set; }
		public bool ClosedShort { get; set; }
		public int Version { get; set; }
		public required List<VendorOrderLineDto> Lines { get; set; }
		public required List<VendorOrderReceiptDto> Receipts { get; set; }
		public required List<VendorOrderEventDto> History { get; set; }
	}

	public sealed class VendorOrderLineWriteDto
	{
		public int ItemId { get; set; }
		public int Quantity { get; set; }
	}

	public class CreateVendorOrderDto
	{
		public int VendorCompanyId { get; set; }
		public DateOnly? OrderDate { get; set; }
		public DateOnly? DeliveryDate { get; set; }
		public string? ShipTo { get; set; }
		/// <summary>1 ground, 2 expedited, 3 overnight, 4 freight, 5 customer pickup.</summary>
		public short? ShippingMethodId { get; set; }
		/// <summary>1 net 30, 2 net 15, 3 due on receipt, 4 card on file, 5 prepaid.</summary>
		public short? PaymentTermId { get; set; }
		/// <summary>Empty: the signed-in user.</summary>
		public int? RequestedByUserId { get; set; }
		public int? OrgUnitId { get; set; }
		public decimal ShippingCost { get; set; }
		public decimal TaxAmount { get; set; }
		public string? Note { get; set; }
		public List<VendorOrderLineWriteDto>? Lines { get; set; }
		/// <summary>The total the user saw; a different one of the server saves nothing.</summary>
		public decimal Total { get; set; }
		/// <summary>Issue at once (create only).</summary>
		public bool Issue { get; set; }
	}

	public sealed class UpdateVendorOrderDto : CreateVendorOrderDto
	{
		public int Version { get; set; }
	}

	public sealed class CreateVendorOrderResultDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
	}

	public sealed class VendorOrderStepDto
	{
		public int Version { get; set; }
		/// <summary>The reason of a cancel; an optional note when closing as short.</summary>
		public string? Note { get; set; }
	}

	public sealed class VendorOrderReceiveLineDto
	{
		public int LineId { get; set; }
		public int Received { get; set; }
		public int Broken { get; set; }
	}

	public sealed class ReceiveVendorOrderDto
	{
		public int Version { get; set; }
		public List<VendorOrderReceiveLineDto>? Lines { get; set; }
		public string? Note { get; set; }
	}

	public sealed class VendorOrderItemDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		public string PartNumber { get; set; } = default!;
		public decimal UnitCost { get; set; }
		public decimal? BundlePrice { get; set; }
		public int BundleQuantity { get; set; }
		public int MinOrder { get; set; }
		/// <summary>Empty for a service.</summary>
		public int? OnHand { get; set; }
		public bool Archived { get; set; }
	}
}
