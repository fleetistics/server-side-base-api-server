namespace api_server.BillingManagement
{
	/// <summary>One step of a return. The customer gets no name and no internal note.</summary>
	public class ReturnEventDto
	{
		public required string Text { get; set; }
		public required DateTime At { get; set; }
		public string? ByName { get; set; }
		public string? InternalNote { get; set; }
	}

	public class ReturnDto
	{
		public required int Id { get; set; }
		/// <summary>"RMA-1001".</summary>
		public required string Number { get; set; }
		public required int OrderId { get; set; }
		public required string OrderNumber { get; set; }
		public int? QuoteId { get; set; }
		public required string AccountName { get; set; }
		public required int LineId { get; set; }
		public int? ShipmentItemId { get; set; }
		public required string Name { get; set; }
		public required string Sku { get; set; }
		public required int Quantity { get; set; }
		/// <summary>1 unused, 2 wrong, damaged or missing on arrival, 3 warranty.</summary>
		public required short KindId { get; set; }
		/// <summary>0 not decided, 1 money, 2 replacement.</summary>
		public required short ResolutionId { get; set; }
		/// <summary>1 requested, 2 approved, 3 received, 4 closed, 5 refused, 6 withdrawn, 7 not accepted.</summary>
		public required short StatusId { get; set; }
		public required string State { get; set; }
		public required bool IsLate { get; set; }
		/// <summary>What the caller can do now.</summary>
		public required List<string> Actions { get; set; }
		public required long Version { get; set; }
		public required DateOnly DeliveredDate { get; set; }
		public required DateTime RequestedAt { get; set; }
		public string? Serials { get; set; }
		public required string Reason { get; set; }
		public required decimal FeePercent { get; set; }
		public required decimal FeeAmount { get; set; }
		public decimal? FinalFeeAmount { get; set; }
		public string? SendTo { get; set; }
		public DateOnly? SendBy { get; set; }
		public required bool ReplacementFirst { get; set; }
		public required bool SellerPaysShipping { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? ReceivedDate { get; set; }
		public short? ConditionId { get; set; }
		public string? CloseNote { get; set; }
		public DateOnly? ReplacementShippedDate { get; set; }
		public string? ReplacementCarrier { get; set; }
		public string? ReplacementTracking { get; set; }
		public string? ReplacementSerials { get; set; }
		public required decimal TakenOffAmount { get; set; }
		public required decimal CreditedAmount { get; set; }
		public required decimal RefundAmount { get; set; }
		/// <summary>The seller only.</summary>
		public string? ExceptionReason { get; set; }
		/// <summary>The seller only.</summary>
		public string? FeeReason { get; set; }
		/// <summary>The seller only.</summary>
		public string? ReceiveNote { get; set; }
		/// <summary>The seller only: plans that still bill.</summary>
		public string? PlanNote { get; set; }
		public required List<ReturnEventDto> History { get; set; }
	}

	public class ReturnKindDto
	{
		public required short KindId { get; set; }
		public required string Name { get; set; }
		public required DateOnly Until { get; set; }
		/// <summary>Inside the policy today.</summary>
		public required bool Allowed { get; set; }
		/// <summary>Why it is closed although the date has not passed; absent otherwise.</summary>
		public string? Reason { get; set; }
	}

	/// <summary>Units of one delivery that can still be returned.</summary>
	public class ReturnOptionDto
	{
		public required int LineId { get; set; }
		public int? ShipmentItemId { get; set; }
		public required string Name { get; set; }
		public required string Sku { get; set; }
		public required DateOnly DeliveredDate { get; set; }
		public required int Left { get; set; }
		/// <summary>The restocking fee of an unused return of 1, 2 … <see cref="Left"/> units, in that order: what the return will store.</summary>
		public required List<decimal> Fees { get; set; }
		public required List<ReturnKindDto> Kinds { get; set; }
	}

	public class ReturnPolicyDto
	{
		public required int UnusedDays { get; set; }
		public required decimal RestockPercent { get; set; }
		public required int ArrivalDays { get; set; }
		public required int WarrantyMonths { get; set; }
		public required int SendDays { get; set; }
	}

	public class OrderReturnsDto
	{
		public required DateOnly Today { get; set; }
		public required string SellerName { get; set; }
		public required ReturnPolicyDto Policy { get; set; }
		public required List<ReturnDto> Returns { get; set; }
		public required List<ReturnOptionDto> Options { get; set; }
		/// <summary>The seller only: the address an approval starts with.</summary>
		public string? DefaultSendTo { get; set; }
	}

	/// <summary>The returns the seller still has to handle, oldest first.</summary>
	public class ReturnListDto
	{
		public required DateOnly Today { get; set; }
		public required List<ReturnDto> Items { get; set; }
	}

	public class ReturnCreateDto
	{
		public int LineId { get; set; }
		public int? ShipmentItemId { get; set; }
		public int Quantity { get; set; }
		public short KindId { get; set; }
		public string? Reason { get; set; }
		public string? Serials { get; set; }
		/// <summary>The seller only: why a return outside the policy is allowed.</summary>
		public string? ExceptionReason { get; set; }
	}

	public class ReturnStepDto
	{
		public long Version { get; set; }
	}

	public class ReturnApproveDto : ReturnStepDto
	{
		public string? SendTo { get; set; }
		/// <summary>A problem on arrival only: 1 money, 2 replacement.</summary>
		public short? ResolutionId { get; set; }
		/// <summary>A problem on arrival paid back only.</summary>
		public decimal? FeePercent { get; set; }
		public bool ReplacementFirst { get; set; }
		public bool SellerPaysShipping { get; set; }
	}

	public class ReturnReasonDto : ReturnStepDto
	{
		public string? Reason { get; set; }
	}

	public class ReturnTrackingDto : ReturnStepDto
	{
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public string? SerialNumbers { get; set; }
	}

	public class ReturnReceiveDto : ReturnStepDto
	{
		public DateOnly? Day { get; set; }
		/// <summary>1 unused, 2 faulty, 3 damaged.</summary>
		public short ConditionId { get; set; }
		public string? Note { get; set; }
	}

	public class ReturnStockItemDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
		public required int Quantity { get; set; }
	}

	/// <summary>What settling a return would do now.</summary>
	public class ReturnSettlementDto
	{
		/// <summary>Why it cannot be settled now; null when it can.</summary>
		public string? Blocked { get; set; }
		/// <summary>No invoice of the order bills the device, so it closes with nothing.</summary>
		public required bool NothingBilled { get; set; }
		public required decimal Value { get; set; }
		public required decimal Fee { get; set; }
		public required decimal TakenOff { get; set; }
		/// <summary>The part that uses up what was written off on the invoice; nothing goes back for it.</summary>
		public required decimal CoveredByWriteOff { get; set; }
		/// <summary>Goes back to the customer, as account credit when no refund is chosen.</summary>
		public required decimal Rest { get; set; }
		/// <summary>The most of the rest that can be recorded as a refund.</summary>
		public required decimal MaxRefund { get; set; }
		/// <summary>The stock items the units can go back to; only for an unused device.</summary>
		public required List<ReturnStockItemDto> StockItems { get; set; }
		public string? PlanNote { get; set; }
	}

	public class ReturnSettleDto : ReturnStepDto
	{
		/// <summary>Null keeps the fee the customer was shown; a lower fee needs a reason.</summary>
		public decimal? Fee { get; set; }
		public string? FeeReason { get; set; }
		/// <summary>Record a refund; otherwise all goes to account credit.</summary>
		public bool Refund { get; set; }
		/// <summary>The figures on the screen; a difference refuses the settlement.</summary>
		public decimal ExpectedTakenOff { get; set; }
		public decimal ExpectedRest { get; set; }
		/// <summary>The stock item that gets the units; null leaves stock as it is.</summary>
		public int? StockItemId { get; set; }
	}
}
