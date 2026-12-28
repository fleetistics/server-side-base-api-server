namespace db_model.BillingManagement
{
	/// <summary>The billing contact of a buyer company, one for all its suppliers. Used when an invoice is issued and on drafts; issued invoices keep their own copy.</summary>
	public class BillingBuyerContact
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string? Name { get; set; }
		public string? Email { get; set; }
		public string? Phone { get; set; }
		public string? Address { get; set; }
		public string? PurchaseOrderNumber { get; set; }
		public int UpdatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One saved change of a billing contact: the values saved, who saved them and when. Append only.</summary>
	public class BillingBuyerContactChange
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string? Name { get; set; }
		public string? Email { get; set; }
		public string? Phone { get; set; }
		public string? Address { get; set; }
		public string? PurchaseOrderNumber { get; set; }
		public int UserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Name, email and address have the lengths of the copies on an invoice, so that issuing never cuts them.</summary>
	public static class BuyerContactLimits
	{
		public const int Name = InvoiceLimits.BuyerContactName;
		public const int Email = InvoiceLimits.BuyerContactEmail;
		public const int Address = InvoiceLimits.BuyerAddress;
		public const int Phone = 40;
		public const int PurchaseOrderNumber = 60;
	}
}
