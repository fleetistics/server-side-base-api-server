namespace api_server.BillingManagement
{
	/// <summary>A document line as the print view shows it.</summary>
	public class PurchaseLineDto
	{
		public required int Id { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required string Unit { get; set; }
		public required decimal Quantity { get; set; }
		public required decimal UnitPrice { get; set; }
		public required decimal LineAmount { get; set; }
		public required bool IsRecurring { get; set; }
	}

	/// <summary>An invoice line. Part: adjustment or monthly on a recurring invoice whose lines are known; else null.</summary>
	public class PurchaseInvoiceLineDto : PurchaseLineDto
	{
		public string? Part { get; set; }
	}

	/// <summary>An order line as its buyer follows it. Kind: hardware, service, plan, other.</summary>
	public class PurchaseOrderLineDto : PurchaseLineDto
	{
		public required string Kind { get; set; }
		public DateOnly? ShippedDate { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? DeliveredDate { get; set; }
		public DateOnly? DoneDate { get; set; }
		public DateOnly? BillingStartDate { get; set; }
		/// <summary>The first month that is no longer charged.</summary>
		public DateOnly? StoppedFrom { get; set; }
	}
}
