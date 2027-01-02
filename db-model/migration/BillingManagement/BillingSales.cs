namespace db_model.BillingManagement
{
	/// <summary>
	/// Marks a quote as a sales quote (Quotes &amp; Orders) and keeps what the document has no column for. A document without this row is an old one and behaves as before.
	/// The order made from a sales quote has no row of its own: it is found by its source quote.
	/// </summary>
	public class BillingSalesQuote
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		/// <summary>From 1; goes up with every revision.</summary>
		public int RevisionNo { get; set; }
		public short PaymentTermId { get; set; }
		public string? ShipToAddress { get; set; }
		/// <summary>Account credit the quote takes; the document's total stays before it.</summary>
		public decimal CreditAmount { get; set; }
		/// <summary>UTC; null while the quote is a draft.</summary>
		public DateTime? SentAt { get; set; }
		public int? SentByUserId { get; set; }
		/// <summary>The address the last email went to; null when none went out.</summary>
		public string? EmailedTo { get; set; }
		/// <summary>Withdrawn or declined: when, by whom and why.</summary>
		public DateTime? ClosedAt { get; set; }
		public int? ClosedByUserId { get; set; }
		public string? CloseReason { get; set; }
		/// <summary>The seller took it back. Stored as Declined, shown as cancelled.</summary>
		public bool IsWithdrawn { get; set; }
		/// <summary>The <see cref="QuotePayMethod"/> values offered; empty: every one the account may use.</summary>
		public List<short> PaymentMethods { get; set; } = [];
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>What a line of a sales quote (and of its order) was priced from, copied when it was saved.</summary>
	public class BillingSalesLine
	{
		public int Id { get; set; }
		public int LineId { get; set; }
		/// <summary>The product category.</summary>
		public short CategoryId { get; set; }
		/// <summary>The catalog section as it was; no foreign key, the section may go.</summary>
		public int? SectionId { get; set; }
		public string? SectionName { get; set; }
		public string? Group { get; set; }
		public string? PartNumber { get; set; }
		public bool Taxable { get; set; }
		/// <summary>Hardware: <see cref="CatalogDelivery"/>.</summary>
		public short? DeliveryId { get; set; }
		public int? RequiredProductId { get; set; }
		/// <summary>Plans: days after delivery until billing starts.</summary>
		public int StartDays { get; set; }
		/// <summary>The unit price before a code or an account discount.</summary>
		public decimal ListPrice { get; set; }
		/// <summary>The quantity the volume price starts at; null without one.</summary>
		public int? TierFromQty { get; set; }
		public bool IsManualPrice { get; set; }
		/// <summary><see cref="SalesReduction"/>.</summary>
		public short Reduction { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One sending of a sales quote. Never changed.</summary>
	public class BillingQuoteRevision
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		public int RevisionNo { get; set; }
		public DateTime SentAt { get; set; }
		public int SentByUserId { get; set; }
		public string? Message { get; set; }
		/// <summary>A JSON list of texts: what changed since the revision before.</summary>
		public string Changes { get; set; } = default!;
		/// <summary>The quote as sent, canonical JSON.</summary>
		public string Content { get; set; } = default!;
		public string Sha256 { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The customer's signature. Never changed or deleted.</summary>
	public class BillingQuoteSignature
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		public int RevisionNo { get; set; }
		public int UserId { get; set; }
		/// <summary>The name as typed.</summary>
		public string SignerName { get; set; } = default!;
		public DateTime SignedAt { get; set; }
		public string? IpAddress { get; set; }
		/// <summary>The signer's title, when given.</summary>
		public string? SignerTitle { get; set; }
		/// <summary>The browser the signature came from; null for signatures made before it was recorded.</summary>
		public string? UserAgent { get; set; }
		public int TermsVersionId { get; set; }
		/// <summary>What was on the screen, canonical JSON; <see cref="Sha256"/> is over this text.</summary>
		public string Content { get; set; } = default!;
		public string Sha256 { get; set; } = default!;
		/// <summary>The <see cref="QuotePayMethod"/> the customer chose; null for quotes signed before it was asked.</summary>
		public short? PaymentMethodId { get; set; }
		public string? PurchaseOrderNumber { get; set; }
		public DateOnly? PurchaseOrderDate { get; set; }
		public decimal? PurchaseOrderLimit { get; set; }
		public DateOnly? PurchaseOrderExpiry { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>How a customer says they will pay a quote. Nothing is charged.</summary>
	public static class QuotePayMethod
	{
		public const short Card = 1;
		public const short Ach = 2;
		public const short Check = 3;
		public const short PurchaseOrder = 4;
		public const int PurchaseOrderNumber = 50;
	}

	/// <summary>Fulfilment of one line of a sales order.</summary>
	public class BillingOrderLineProgress
	{
		public int Id { get; set; }
		public int LineId { get; set; }
		public DateOnly? ShippedDate { get; set; }
		public string? Carrier { get; set; }
		public string? TrackingNumber { get; set; }
		public DateOnly? DeliveredDate { get; set; }
		/// <summary>Services.</summary>
		public DateOnly? DoneDate { get; set; }
		/// <summary>Plans: the day staff started billing by hand.</summary>
		public DateOnly? BillingEnabledDate { get; set; }
		/// <summary>Plans: the exact day billing starts.</summary>
		public DateOnly? BillingStartDate { get; set; }
		/// <summary>False while days between the start and the first billed month are not billed.</summary>
		public bool FirstDaysBilled { get; set; }
		/// <summary>Units of a plan line taken off by returns before its charge was billed.</summary>
		public int ReturnedUnits { get; set; }
		public int UpdatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Why a line's price is below its list price.</summary>
	public static class SalesReduction
	{
		public const short None = 0;
		public const short Code = 1;
		public const short AccountDiscount = 2;
	}

	public static class SalesQuoteLimits
	{
		public const int CloseReason = 500;
		public const int Message = 500;
		public const int SignerName = 150;
		public const int SignerNameMin = 2;
		public const int IpAddress = 45;
		public const int Carrier = 20;
		public const int TrackingNumber = 100;
		public const int Email = 256;
		public const int Sha256 = 64;
		/// <summary>Days a new quote is valid.</summary>
		public const int ValidDays = 30;
	}
}
