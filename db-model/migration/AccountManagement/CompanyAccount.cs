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
		public DateTime LatestUpdate { get; set; }
	}
}
