namespace api_server.BillingManagement
{
	/// <summary>One line as the wizard sends it. A price is sent only when it was typed by hand.</summary>
	public class SalesLineInDto
	{
		public int ProductId { get; set; }
		/// <summary>A whole number from 1.</summary>
		public decimal Quantity { get; set; }
		public decimal? ManualPrice { get; set; }
	}

	/// <summary>A sales quote as the wizard holds it. Prices, tax and totals are never sent: the server calculates them.</summary>
	public class SalesQuoteWriteDto
	{
		/// <summary>The customer's request this new quote answers; read on create only.</summary>
		public int? RequestId { get; set; }
		public int BuyerCompanyId { get; set; }
		public int BuyerContactUserId { get; set; }
		public List<SalesLineInDto>? Lines { get; set; }
		public string? PromotionCode { get; set; }
		/// <summary>Use account credit: the smaller of the total and what the account has left.</summary>
		public bool UseCredit { get; set; }
		/// <summary>Null = the newest version when the quote is sent.</summary>
		public int? TermsVersionId { get; set; }
		public short PaymentTermId { get; set; }
		public string? ShipToAddress { get; set; }
		public DateOnly? ExpiryDate { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		/// <summary>The methods offered to the signer: 1 credit card, 2 ACH, 3 check, 4 purchase order. Null = all the account may use.</summary>
		public List<short>? PaymentMethods { get; set; }
	}

	public class SalesPreviewDto : SalesQuoteWriteDto
	{
		/// <summary>The quote being edited or revised: its own code use and credit do not count against it.</summary>
		public int? QuoteId { get; set; }
	}

	public class SalesQuotePutDto : SalesQuoteWriteDto
	{
		public long Version { get; set; }
	}

	/// <summary>The figures on the screen when staff pressed Send. Nothing is sent when the server calculates others.</summary>
	public class SalesSendDto
	{
		public long Version { get; set; }
		public decimal ExpectedTotal { get; set; }
		public decimal ExpectedMonthly { get; set; }
		public decimal ExpectedCredit { get; set; }
		/// <summary>True after staff confirmed that the plan quantities differ on purpose.</summary>
		public bool QuantitiesConfirmed { get; set; }
	}

	public class SalesReviseDto : SalesQuoteWriteDto
	{
		public long Version { get; set; }
		public decimal ExpectedTotal { get; set; }
		public decimal ExpectedMonthly { get; set; }
		public decimal ExpectedCredit { get; set; }
		public bool QuantitiesConfirmed { get; set; }
		/// <summary>Shown to the customer with the list of changes.</summary>
		public string? Message { get; set; }
	}

	public class SalesReasonDto
	{
		public long Version { get; set; }
		public string? Reason { get; set; }
	}

	public class SalesStepDto
	{
		/// <summary>The order's version.</summary>
		public long Version { get; set; }
	}

	public class SalesDayDto : SalesStepDto
	{
		public DateOnly? Day { get; set; }
	}

	public class SalesShipDto : SalesStepDto
	{
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
	}

	public class SalesLineDto
	{
		public required int LineId { get; set; }
		public required int ProductId { get; set; }
		public required string Sku { get; set; }
		public string? PartNumber { get; set; }
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required string Unit { get; set; }
		public required short CategoryId { get; set; }
		public string? SectionName { get; set; }
		public string? Group { get; set; }
		public required int Quantity { get; set; }
		public required decimal UnitPrice { get; set; }
		/// <summary>The unit price before a code or an account discount.</summary>
		public required decimal ListPrice { get; set; }
		public required decimal LineAmount { get; set; }
		public required bool IsRecurring { get; set; }
		public required bool Taxable { get; set; }
		public short? DeliveryId { get; set; }
		public int? RequiredProductId { get; set; }
		public required int StartDays { get; set; }
		public int? TierFromQty { get; set; }
		public required bool IsManualPrice { get; set; }
		/// <summary>0 none, 1 code, 2 account discount.</summary>
		public required short Reduction { get; set; }
	}

	public class SalesPreviewResultDto
	{
		/// <summary>In the order sent; LineId is 0.</summary>
		public required List<SalesLineDto> Lines { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public required decimal TaxAmount { get; set; }
		public required decimal Total { get; set; }
		public required decimal Credit { get; set; }
		public required decimal CreditLeft { get; set; }
		public required decimal Due { get; set; }
		public required decimal RecurringMonthly { get; set; }
		/// <summary>The accepted code, else null.</summary>
		public string? PromotionCode { get; set; }
		/// <summary>Why the entered code is not used.</summary>
		public string? PromotionProblem { get; set; }
		public required decimal AccountDiscountPercent { get; set; }
		/// <summary>The account has a discount and the code replaces it.</summary>
		public required bool AccountDiscountReplaced { get; set; }
		/// <summary>What blocks sending; a draft can still be saved.</summary>
		public required List<string> Problems { get; set; }
		/// <summary>Plan quantities that differ; sending asks to confirm them.</summary>
		public required List<string> Warnings { get; set; }
		/// <summary>For a sent quote: what a revision would change.</summary>
		public required List<string> Changes { get; set; }
		/// <summary>The access fee text the quote will carry; null when none.</summary>
		public string? AccessFeeNote { get; set; }
	}

	public class SalesRowDto
	{
		/// <summary>The quote's id.</summary>
		public required int Id { get; set; }
		public required string Number { get; set; }
		/// <summary>False for a quote made on the old Billing pages.</summary>
		public required bool IsSalesQuote { get; set; }
		/// <summary>draft, sent, fulfilling, complete, declined or cancelled.</summary>
		public required string State { get; set; }
		public required bool IsExpired { get; set; }
		public required int BuyerCompanyId { get; set; }
		public required string AccountName { get; set; }
		public required string AccountNumber { get; set; }
		public required string ContactName { get; set; }
		public string? ContactEmail { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required DateOnly ExpiryDate { get; set; }
		/// <summary>One-time, with tax, after account credit.</summary>
		public required decimal Due { get; set; }
		public required decimal RecurringMonthly { get; set; }
		public string? PaymentTerm { get; set; }
		public required string CreatedByName { get; set; }
		/// <summary>When the last reminder went out.</summary>
		public DateTime? RemindedAt { get; set; }
		public int? OrderId { get; set; }
		public string? OrderNumber { get; set; }
	}

	public class SalesFiguresDto
	{
		public required int Awaiting { get; set; }
		public required decimal AwaitingOneTime { get; set; }
		public required int Fulfilling { get; set; }
		/// <summary>Monthly amounts of the accepted quotes whose order is not cancelled.</summary>
		public required decimal MonthlyBooked { get; set; }
		public required int Drafts { get; set; }
	}

	public class SalesPaymentTermDto
	{
		public required short Id { get; set; }
		public required string Name { get; set; }
	}

	public class SalesReminderDto
	{
		public required string SentTo { get; set; }
		public required DateTime SentAt { get; set; }
	}

	public class SalesListDto
	{
		public required List<SalesRowDto> Items { get; set; }
		public required SalesFiguresDto Figures { get; set; }
		public required DateOnly Today { get; set; }
		public required string TimeZoneId { get; set; }
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public required bool TaxRateIsSet { get; set; }
		public required List<SalesPaymentTermDto> PaymentTerms { get; set; }
	}

	public class SalesContactDto
	{
		public required int UserId { get; set; }
		public required string Name { get; set; }
		public string? Email { get; set; }
	}

	public class SalesAccountDto
	{
		public required int CompanyId { get; set; }
		public required string Name { get; set; }
		public required string AccountNumber { get; set; }
		public required bool TaxExempt { get; set; }
		public required decimal DiscountPercent { get; set; }
		public required short PaymentTermId { get; set; }
		public required List<SalesContactDto> Contacts { get; set; }
		public bool PurchaseOrdersAllowed { get; set; }
	}

	public class SalesAccountListDto
	{
		public required List<SalesAccountDto> Items { get; set; }
		public required bool HasMore { get; set; }
	}

	public class SalesRevisionDto
	{
		public required int RevisionNo { get; set; }
		public required DateTime SentAt { get; set; }
		public required string SentByName { get; set; }
		public string? Message { get; set; }
		public required List<string> Changes { get; set; }
		public required decimal Total { get; set; }
		public required decimal RecurringMonthly { get; set; }
	}

	/// <summary>The signed copy, read from the stored text only.</summary>
	public class SalesSignatureDto
	{
		public required string SignerName { get; set; }
		public required string UserName { get; set; }
		public required DateTime SignedAt { get; set; }
		public string? IpAddress { get; set; }
		public required string Sha256 { get; set; }
		public required SalesSignedCopy Copy { get; set; }
	}

	public class SalesOrderLineDto
	{
		public required int LineId { get; set; }
		public required string Name { get; set; }
		public required string Sku { get; set; }
		public string? PartNumber { get; set; }
		public required string Unit { get; set; }
		public required short CategoryId { get; set; }
		public required int Quantity { get; set; }
		public required decimal UnitPrice { get; set; }
		public required decimal LineAmount { get; set; }
		public required bool IsRecurring { get; set; }
		public short? DeliveryId { get; set; }
		public required int StartDays { get; set; }
		public DateOnly? ShippedDate { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? DeliveredDate { get; set; }
		public DateOnly? DoneDate { get; set; }
		public DateOnly? BillingEnabledDate { get; set; }
		public DateOnly? BillingStartDate { get; set; }
		/// <summary>The first month the recurring run bills.</summary>
		public DateOnly? StartMonth { get; set; }
		/// <summary>False while the days from the start to the first billed month are still to be billed; null without a start, or when a stop or cancellation means they never are.</summary>
		public bool? FirstDaysBilled { get; set; }
		/// <summary>The month from which the recurring charge is stopped.</summary>
		public DateOnly? StoppedFrom { get; set; }
	}

	public class SalesOrderDto
	{
		public string? PurchaseOrderNumber { get; set; }
		/// <summary>Null when none were entered.</summary>
		public SalesSiteDto? Site { get; set; }
		/// <summary>"required", "optional" or "none".</summary>
		public string? SiteMode { get; set; }
		/// <summary>Oldest first, cancelled ones included.</summary>
		public List<ShipmentDto> Shipments { get; set; } = [];
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required short StatusId { get; set; }
		public required long Version { get; set; }
		public DateTime? ClosedAt { get; set; }
		public string? CancelReason { get; set; }
		public required List<SalesOrderLineDto> Lines { get; set; }
		public int? InvoiceId { get; set; }
		public string? InvoiceNumber { get; set; }
		public short? InvoiceStatusId { get; set; }
	}

	public class SalesDetailDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required string State { get; set; }
		public required bool IsExpired { get; set; }
		public required long Version { get; set; }
		public required int RevisionNo { get; set; }
		public required int BuyerCompanyId { get; set; }
		public required string AccountName { get; set; }
		public required string AccountNumber { get; set; }
		public required int BuyerContactUserId { get; set; }
		public required string ContactName { get; set; }
		public string? ContactEmail { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required DateOnly ExpiryDate { get; set; }
		public required DateTime CreationDate { get; set; }
		public required string CreatedByName { get; set; }
		public DateTime? SentAt { get; set; }
		/// <summary>The address the last email went to; null when none went out.</summary>
		public string? EmailedTo { get; set; }
		public DateTime? ClosedAt { get; set; }
		public string? CloseReason { get; set; }
		public required bool IsWithdrawn { get; set; }
		public required List<SalesLineDto> Lines { get; set; }
		public required decimal Subtotal { get; set; }
		public required decimal TaxRate { get; set; }
		/// <summary>Any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }
		public required decimal TaxAmount { get; set; }
		public required decimal Total { get; set; }
		public required decimal Credit { get; set; }
		public required decimal Due { get; set; }
		public required decimal RecurringMonthly { get; set; }
		/// <summary>As stored; empty = all the account may use.</summary>
		public List<short> PaymentMethods { get; set; } = [];
		/// <summary>The access fee text of the last revision sent.</summary>
		public string? AccessFeeNote { get; set; }
		public required short PaymentTermId { get; set; }
		public required string PaymentTerm { get; set; }
		public string? ShipToAddress { get; set; }
		public string? CustomerNotes { get; set; }
		public string? InternalNotes { get; set; }
		public string? PromotionCode { get; set; }
		public int? TermsVersionId { get; set; }
		public string? TermsTitle { get; set; }
		public string? TermsVersion { get; set; }
		public required List<SalesRevisionDto> Revisions { get; set; }
		public SalesSignatureDto? Signature { get; set; }
		public SalesOrderDto? Order { get; set; }
	}

	/// <summary>The answer of send and revise.</summary>
	public class SalesSentDto
	{
		public required bool EmailSent { get; set; }
		public required SalesDetailDto Quote { get; set; }
	}
}

namespace api_server.BillingManagement
{
	/// <summary>A sales quote as its buyer signs it: exactly what the last revision showed.</summary>
	public class SalesSigningDto
	{
		public required SalesSnapshot Quote { get; set; }
		/// <summary>The quote has devices: plans start after their delivery, not after signing. Not part of the signed content.</summary>
		public required bool HasHardware { get; set; }
		/// <summary>The consent to sign electronically the signer has to tick.</summary>
		public required string ConsentText { get; set; }
		/// <summary>"required", "optional" or "none": whether delivery details are asked.</summary>
		public required string SiteMode { get; set; }
		public required bool AsksInstallDate { get; set; }
		/// <summary>The seller's calendar day.</summary>
		public required DateOnly Today { get; set; }
		/// <summary>The caller's own saved delivery locations, the default first.</summary>
		public required List<SavedLocationDto> SavedLocations { get; set; }
		/// <summary>sent, expired, accepted, declined or withdrawn.</summary>
		public required string State { get; set; }
		/// <summary>The token sign sends back.</summary>
		public required long Version { get; set; }
		public required bool CanSign { get; set; }
		public string? WhyNot { get; set; }
		/// <summary>What changed since the revision before; empty for the first.</summary>
		public required List<string> Changes { get; set; }
		public string? Message { get; set; }
		public SalesSignatureDto? Signature { get; set; }
		/// <summary>The methods the signer may choose: 1 credit card, 2 ACH, 3 check, 4 purchase order.</summary>
		public List<short> PaymentMethods { get; set; } = [];
	}

	public class SalesSignDto
	{
		public int RevisionNo { get; set; }
		public long Version { get; set; }
		public bool Agreed { get; set; }
		/// <summary>The signer's name as typed.</summary>
		public string? Name { get; set; }
		/// <summary>The consent to sign electronically is ticked.</summary>
		public bool Consented { get; set; }
		public string? Title { get; set; }
		/// <summary>As the browser names it.</summary>
		public string? TimeZone { get; set; }
		public string? Screen { get; set; }
		public List<SalesSignStep>? Steps { get; set; }
		public SalesSiteDto? Site { get; set; }
		public bool SaveSiteAsDefault { get; set; }
		/// <summary>Required: 1 credit card, 2 ACH, 3 check, 4 purchase order.</summary>
		public short? PaymentMethodId { get; set; }
		public string? PurchaseOrderNumber { get; set; }
		public DateOnly? PurchaseOrderDate { get; set; }
		public decimal? PurchaseOrderLimit { get; set; }
		public DateOnly? PurchaseOrderExpiry { get; set; }
	}

	public class SalesDeclineDto
	{
		/// <summary>The revision and version on screen, as for signing.</summary>
		public int RevisionNo { get; set; }
		public long Version { get; set; }
		public string? Reason { get; set; }
	}
}
