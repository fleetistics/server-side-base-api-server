namespace api_server.AccountManagement
{
	/// <summary>The payment settings of one account, for the staff who keep the book.</summary>
	public class PaymentSettingsDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		public required bool PurchaseOrdersAllowed { get; set; }
		public required bool FeeEnabled { get; set; }
		/// <summary>Dollars per billed unit per month.</summary>
		public required decimal FeeRate { get; set; }
		/// <summary>The first month with the fee; null: not started.</summary>
		public DateOnly? FeeStartMonth { get; set; }
		/// <summary>The seller's current month: the earliest month a start may be set to.</summary>
		public required DateOnly CurrentMonth { get; set; }
		/// <summary>False once the start month has begun.</summary>
		public required bool CanChangeStart { get; set; }
		public required long Version { get; set; }
		/// <summary>Newest first.</summary>
		public required List<PaymentLogDto> Log { get; set; }
	}

	public class PaymentLogDto
	{
		/// <summary>1 purchase orders, 2 fee, 3 fee rate, 4 fee start, 5 reactivated.</summary>
		public required short KindId { get; set; }
		public string? OldValue { get; set; }
		public string? NewValue { get; set; }
		public string? Reason { get; set; }
		public string? By { get; set; }
		/// <summary>Unix seconds.</summary>
		public required long Date { get; set; }
	}

	public class PaymentSettingsPutDto
	{
		public bool PurchaseOrdersAllowed { get; set; }
		public bool FeeEnabled { get; set; }
		public decimal FeeRate { get; set; }
		public DateOnly? FeeStartMonth { get; set; }
		/// <summary>Required.</summary>
		public long? Version { get; set; }
	}

	public class FeeStartPreviewDto
	{
		public required DateOnly CurrentMonth { get; set; }
		/// <summary>Accounts with the fee on and no start month.</summary>
		public required int Count { get; set; }
		/// <summary>Accounts without a start month that are left out because their fee is off.</summary>
		public required int LeftOutFeeOff { get; set; }
	}

	public class FeeStartDto
	{
		public DateOnly Month { get; set; }
		/// <summary>The number the window showed.</summary>
		public int Count { get; set; }
	}

	/// <summary>What a customer reads about its own account with the operator. No log, no names, no internal marks.</summary>
	public class MyPaymentSettingsDto
	{
		/// <summary>False when the company is in no operator's book; the other values then mean nothing.</summary>
		public required bool IsAccount { get; set; }
		public string? SellerName { get; set; }
		public required bool PurchaseOrdersAllowed { get; set; }
		public required bool FeeEnabled { get; set; }
		public required decimal FeeRate { get; set; }
		public DateOnly? FeeStartMonth { get; set; }
	}
}
