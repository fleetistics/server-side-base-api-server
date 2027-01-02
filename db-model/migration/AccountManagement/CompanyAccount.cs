namespace db_model.AccountManagement
{
	/// <summary>"Company <see cref="CompanyId"/> is a customer account of owner company <see cref="OwnerCompanyId"/>." One row per (owner, account). Created only by "Add account" and by the seed migration; nothing deletes it.</summary>
	public class CompanyAccount
	{
		public int Id { get; set; }
		/// <summary>The account company (kind Account).</summary>
		public int CompanyId { get; set; }
		/// <summary>The operator whose book this row is in. Every list filters by it.</summary>
		public int OwnerCompanyId { get; set; }
		/// <summary>True when the creation of this row also created the owner → account row in <c>crm_company_contact</c>. The seed's Down removes only those links.</summary>
		public bool ContactLinkCreated { get; set; }
		/// <summary>Quotes and orders for this account copy a tax rate of 0.</summary>
		public bool TaxExempt { get; set; }
		/// <summary>Percent 0..100, applied to the one-time subtotal of the account's orders.</summary>
		public decimal DiscountPercent { get; set; }
		/// <summary>A BillingPaymentTerm id (Net 30 by default).</summary>
		public short PaymentTermId { get; set; } = db_model.BillingManagement.BillingPaymentTerm.Net30;
		/// <summary>Staff allow this account to pay by purchase order.</summary>
		public bool PurchaseOrdersAllowed { get; set; }
		/// <summary>The application access fee. It is billed only with a <see cref="FeeStartMonth"/> and a rate above 0.</summary>
		public bool FeeEnabled { get; set; } = true;
		/// <summary>Dollars per billed unit per month.</summary>
		public decimal FeeRate { get; set; } = AccountFee.DefaultRate;
		/// <summary>The first month that carries the fee (the first of a month); null: not started.</summary>
		public DateOnly? FeeStartMonth { get; set; }
		/// <summary>The fee starts with the first signed quote that names it. True for accounts added after the release.</summary>
		public bool FeeStartsWithQuote { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class AccountFee
	{
		public const decimal DefaultRate = 0.90m;
		public const string Sku = "FLT-AAF";
		public const string Name = "Application access fee";
	}

	public static class AccountPaymentLogKind
	{
		public const short PurchaseOrders = 1;
		public const short Fee = 2;
		public const short FeeRate = 3;
		public const short FeeStart = 4;
		public const short Reactivated = 5;
	}

	/// <summary>One change of an account's payment settings. Rows are only added.</summary>
	public class CompanyAccountPaymentLog
	{
		public int Id { get; set; }
		public int OwnerCompanyId { get; set; }
		public int CompanyId { get; set; }
		/// <summary>An <see cref="AccountPaymentLogKind"/> value.</summary>
		public short KindId { get; set; }
		public string? OldValue { get; set; }
		public string? NewValue { get; set; }
		/// <summary>Why, when no person chose it: "signed quote Q-1001".</summary>
		public string? Reason { get; set; }
		public int UserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
