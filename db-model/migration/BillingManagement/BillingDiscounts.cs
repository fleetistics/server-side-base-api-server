namespace db_model.BillingManagement
{
	/// <summary>A promotion code of a selling company. Never deleted, only turned off.</summary>
	public class BillingPromotionCode
	{
		public int Id { get; set; }
		/// <summary>The owning (selling) company. Every query filters by it.</summary>
		public int SellerCompanyId { get; set; }
		/// <summary>In capitals, unique per seller.</summary>
		public string Code { get; set; } = default!;
		/// <summary><see cref="PromotionKind"/>.</summary>
		public short KindId { get; set; }
		public decimal Value { get; set; }
		/// <summary><see cref="PromotionAppliesTo"/>.</summary>
		public short AppliesToId { get; set; }
		/// <summary>First and last day, both included, by the company's calendar.</summary>
		public DateOnly StartDate { get; set; }
		public DateOnly EndDate { get; set; }
		public int? MaxUses { get; set; }
		public bool OncePerAccount { get; set; }
		public bool IsActive { get; set; }
		public string? Note { get; set; }
		public int CreatedByUserId { get; set; }
		/// <summary>UTC.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A catalog section a code is limited to. A code without rows applies to every section.</summary>
	public class BillingPromotionCodeSection
	{
		public int Id { get; set; }
		public int PromotionCodeId { get; set; }
		public int SectionId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The code a quote carries.</summary>
	public class BillingDocumentPromotion
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		public int PromotionCodeId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Money a selling company has given an account. What is left of it is always calculated from its entries.</summary>
	public class BillingAccountCredit
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		public int BuyerCompanyId { get; set; }
		/// <summary>1, 2, 3 … per seller.</summary>
		public int Number { get; set; }
		public decimal Amount { get; set; }
		public string Reason { get; set; } = default!;
		/// <summary>The return this credit was given for.</summary>
		public int? ReturnId { get; set; }
		public int CreatedByUserId { get; set; }
		/// <summary>UTC.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime? VoidedAt { get; set; }
		public int? VoidedByUserId { get; set; }
		public string? VoidReason { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A part of a credit taken by a document. It counts until it is released.</summary>
	public class BillingAccountCreditEntry
	{
		public int Id { get; set; }
		public int CreditId { get; set; }
		public int DocumentId { get; set; }
		/// <summary><see cref="CreditEntryKind"/>.</summary>
		public short KindId { get; set; }
		public decimal Amount { get; set; }
		public int? CreatedByUserId { get; set; }
		/// <summary>UTC.</summary>
		public DateTime CreationDate { get; set; }
		public DateTime? ReleasedAt { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class PromotionKind
	{
		public const short Percent = 1;
		/// <summary>An amount off each unit.</summary>
		public const short Amount = 2;
	}

	public static class PromotionAppliesTo
	{
		public const short OneTime = 1;
		public const short Monthly = 2;
		public const short Everything = 3;
	}

	public static class CreditEntryKind
	{
		/// <summary>Set aside for a sent quote.</summary>
		public const short SetAside = 1;
		/// <summary>Used on an invoice.</summary>
		public const short Used = 2;
	}

	public static class DiscountLimits
	{
		public const int Code = 20;
		public const int Note = 200;
		public const int Reason = 200;
		public const decimal MaxAmount = 1_000_000m;
		public const int Accounts = 20;
	}
}
