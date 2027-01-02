namespace api_server.AccountManagement
{
	/// <summary>One customer account in the caller's book.</summary>
	public class CompanyAccountDto
	{
		/// <summary>The account company's id (the key of the row in the caller's book).</summary>
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		/// <summary>CompanyInfo.AccountNumber, or ORG-{CompanyId:D5} when there is none (null, empty or white space).</summary>
		public required string AccountNumber { get; set; }
		/// <summary>The account's devices in status Active (1) or MobileLogOutInactive (12).</summary>
		public required int Vehicles { get; set; }
		/// <summary>Open balance: Total - PaidAmount - WrittenOffAmount over the issued invoices with a balance (item 15). 0 when there are none.</summary>
		public required decimal Balance { get; set; }
		/// <summary>The part of the balance whose invoices are past their due date (seller's zone).</summary>
		public required decimal PastDue { get; set; }
		/// <summary>Monthly recurring revenue: the sum of the account's active recurring charges.</summary>
		public required decimal Mrr { get; set; }
		/// <summary>active, at-risk (an issued invoice is past due), suspended or archived.</summary>
		public required string Status { get; set; }
		/// <summary>The caller's orders for this account that are not cancelled. Like the two below it is read for the list only.</summary>
		public int Orders { get; set; }
		/// <summary>The same date as on the account's own Billing page; null without a contact link, order or invoice.</summary>
		public DateOnly? CustomerSince { get; set; }
		public string? PaymentTermName { get; set; }
		public bool PurchaseOrdersAllowed { get; set; }
		public bool FeeEnabled { get; set; }
		/// <summary>The first month with the access fee; null: not started.</summary>
		public DateOnly? FeeStartMonth { get; set; }
	}
}
