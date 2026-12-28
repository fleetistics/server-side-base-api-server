namespace api_server.BillingManagement
{
	public class PromotionCodeListDto
	{
		/// <summary>Today in the company's time zone; the states are decided by it.</summary>
		public required DateOnly Today { get; set; }
		/// <summary>Newest first.</summary>
		public required List<PromotionCodeDto> Codes { get; set; }
	}

	public class PromotionSectionDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
	}

	public class PromotionCodeDto
	{
		public required int Id { get; set; }
		public required string Code { get; set; }
		/// <summary>1 percent, 2 amount off each unit.</summary>
		public required short KindId { get; set; }
		public required decimal Value { get; set; }
		/// <summary>1 one-time items, 2 monthly plans, 3 everything.</summary>
		public required short AppliesToId { get; set; }
		public required DateOnly StartDate { get; set; }
		public required DateOnly EndDate { get; set; }
		public int? MaxUses { get; set; }
		public required bool OncePerAccount { get; set; }
		public required bool IsActive { get; set; }
		public string? Note { get; set; }
		/// <summary>Empty means every section.</summary>
		public required List<PromotionSectionDto> Sections { get; set; }
		/// <summary>Sent and accepted quotes that carry it.</summary>
		public required int Uses { get; set; }
		/// <summary>A customer has seen it: code, kind, value, applies to, sections and once per account can no longer change.</summary>
		public required bool IsLocked { get; set; }
		/// <summary>1 active, 2 not started, 3 ended, 4 off.</summary>
		public required short StateId { get; set; }
		public required string Version { get; set; }
	}

	public class PromotionCodeWriteDto
	{
		public string? Code { get; set; }
		public short KindId { get; set; }
		public decimal? Value { get; set; }
		public short AppliesToId { get; set; }
		public DateOnly? StartDate { get; set; }
		public DateOnly? EndDate { get; set; }
		/// <summary>Empty for no limit.</summary>
		public decimal? MaxUses { get; set; }
		public bool OncePerAccount { get; set; }
		public string? Note { get; set; }
		public List<int>? SectionIds { get; set; }
		/// <summary>Of the code being changed.</summary>
		public string? Version { get; set; }
	}

	public class PromotionActiveDto
	{
		public bool IsActive { get; set; }
		public string? Version { get; set; }
	}

	public class AccountCreditDto
	{
		public required int Id { get; set; }
		/// <summary>CR-0001.</summary>
		public required string Number { get; set; }
		public required int BuyerCompanyId { get; set; }
		public required string AccountName { get; set; }
		public required decimal Amount { get; set; }
		public required decimal Used { get; set; }
		public required decimal SetAside { get; set; }
		public required decimal Left { get; set; }
		public required string Reason { get; set; }
		public string? AuthorName { get; set; }
		public required DateTime CreationDate { get; set; }
		public DateTime? VoidedAt { get; set; }
		public string? VoidedByName { get; set; }
		public string? VoidReason { get; set; }
		public required string Version { get; set; }
	}

	public class AccountCreditCreateDto
	{
		public int? BuyerCompanyId { get; set; }
		public decimal? Amount { get; set; }
		public string? Reason { get; set; }
	}

	public class AccountCreditVoidDto
	{
		public string? Reason { get; set; }
		public string? Version { get; set; }
	}

	public class CreditAccountDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		public required string AccountNumber { get; set; }
	}

	public class CreditAccountListDto
	{
		public required List<CreditAccountDto> Items { get; set; }
		public required bool HasMore { get; set; }
	}
}
