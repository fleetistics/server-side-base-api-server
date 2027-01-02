namespace db_model.BillingManagement
{
	/// <summary>A return of delivered devices. The money and stock it moved are written on it; the issued invoice and its lines are never changed.</summary>
	public class BillingReturn
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		public int BuyerCompanyId { get; set; }
		/// <summary>1001, 1002 ... per seller; shown as RMA-1001.</summary>
		public int Number { get; set; }
		public int OrderId { get; set; }
		public int LineId { get; set; }
		/// <summary>Null for a line that was shipped before shipments existed.</summary>
		public int? ShipmentItemId { get; set; }
		public short KindId { get; set; }
		public short ResolutionId { get; set; }
		public short StatusId { get; set; }
		public int Quantity { get; set; }
		/// <summary>The delivery day the last day of the policy counts from.</summary>
		public DateOnly DeliveredDate { get; set; }
		public string? Serials { get; set; }
		public string Reason { get; set; } = default!;
		/// <summary>Why staff allowed a return outside the policy. Internal: never shown to the buyer.</summary>
		public string? ExceptionReason { get; set; }
		public int RequestedByUserId { get; set; }
		public bool RequestedByStaff { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>The fee the customer was shown: at the request, or at the approval of a problem on arrival.</summary>
		public decimal FeePercent { get; set; }
		public decimal FeeAmount { get; set; }
		/// <summary>Set only when staff lowered the fee at settlement.</summary>
		public decimal? FinalFeeAmount { get; set; }
		public string? FeeReason { get; set; }
		public int? FeeChangedByUserId { get; set; }
		public DateTime? FeeChangedAt { get; set; }
		public string? SendTo { get; set; }
		public DateOnly? SendBy { get; set; }
		public bool ReplacementFirst { get; set; }
		public bool SellerPaysShipping { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? ReceivedDate { get; set; }
		public short? ConditionId { get; set; }
		public string? ReceiveNote { get; set; }
		/// <summary>Why it was refused or not accepted; the buyer reads it.</summary>
		public string? CloseNote { get; set; }
		public DateTime? ClosedAt { get; set; }
		public DateOnly? ReplacementShippedDate { get; set; }
		public string? ReplacementCarrier { get; set; }
		public string? ReplacementTracking { get; set; }
		public string? ReplacementSerials { get; set; }
		public int? InvoiceId { get; set; }
		/// <summary>Goods and their tax, before the fee.</summary>
		public decimal ValueAmount { get; set; }
		public decimal TakenOffAmount { get; set; }
		public decimal CreditedAmount { get; set; }
		/// <summary>Recorded only; the portal sends no money.</summary>
		public decimal RefundAmount { get; set; }
		public int? StockItemId { get; set; }
		/// <summary>Plans of the returned devices that still bill; read by staff.</summary>
		public string? PlanNote { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One step of a return. <see cref="Text"/> is read by the buyer too; <see cref="InternalNote"/> only by the seller.</summary>
	public class BillingReturnEvent
	{
		public int Id { get; set; }
		public int ReturnId { get; set; }
		public int UserId { get; set; }
		public DateTime CreationDate { get; set; }
		public string Text { get; set; } = default!;
		public string? InternalNote { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A reminder of a sent quote that was handed to the email sender.</summary>
	public class BillingQuoteReminder
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		public int QuoteId { get; set; }
		public int SentByUserId { get; set; }
		public DateTime SentAt { get; set; }
		public string SentTo { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A payment issue of one invoice marked as resolved. It changes nothing on the invoice.</summary>
	public class BillingPaymentIssueMark
	{
		public int Id { get; set; }
		public int SellerCompanyId { get; set; }
		public int InvoiceId { get; set; }
		public short KindId { get; set; }
		public int ResolvedByUserId { get; set; }
		public DateTime ResolvedAt { get; set; }
		public int? ReopenedByUserId { get; set; }
		public DateTime? ReopenedAt { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class ReturnKind
	{
		public const short Unused = 1;
		public const short Arrival = 2;
		public const short Warranty = 3;
	}

	public static class ReturnResolution
	{
		public const short Undecided = 0;
		public const short Money = 1;
		public const short Replacement = 2;
	}

	public static class ReturnStatus
	{
		public const short Requested = 1;
		public const short Approved = 2;
		public const short Received = 3;
		public const short Closed = 4;
		public const short Refused = 5;
		public const short Withdrawn = 6;
		public const short NotAccepted = 7;
	}

	public static class ReturnCondition
	{
		public const short Unused = 1;
		public const short Faulty = 2;
		public const short Damaged = 3;
	}

	public static class PaymentIssueKind
	{
		public const short PastDue = 1;
		public const short Watch = 2;
	}

	public static class ReturnLimits
	{
		public const int Reason = 500;
		public const int Address = 400;
		public const int Note = 500;
		public const int Serials = 4000;
		public const int Carrier = 20;
		public const int TrackingNumber = 100;
		public const int EventText = 1000;
		public const int Email = 256;
	}
}
