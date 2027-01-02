namespace db_model.BillingManagement
{
	/// <summary>
	/// One billing document of a seller company: a quote now, an order or an invoice later (<see cref="DocumentTypeId"/>). Never deleted.
	/// Type-only columns of later items are nullable and guarded by a per-type CK_ check.
	/// </summary>
	public class BillingDocument
	{
		public int Id { get; set; }
		/// <summary>The issuing company. Every query filters by it.</summary>
		public int SellerCompanyId { get; set; }
		/// <summary>A <see cref="BillingDocumentType"/> id.</summary>
		public short DocumentTypeId { get; set; }
		/// <summary>A <see cref="BillingDocumentContext"/> id. A document of a job has the job as <see cref="SourceId"/>.</summary>
		public short ContextId { get; set; }
		/// <summary>The document this one came from (quote to order and so on). No foreign key: its target depends on the context.</summary>
		public int? SourceId { get; set; }
		/// <summary>"Q-2026-0001": type prefix, year of the issue date at the first save, a per-seller counter. Never changes, even when the issue date moves to another year.</summary>
		public string Number { get; set; } = default!;
		/// <summary>A <see cref="BillingDocumentStatus"/> id.</summary>
		public short StatusId { get; set; }
		/// <summary>The buyer company, derived by the server from the buyer contact.</summary>
		public int BuyerCompanyId { get; set; }
		/// <summary>The buyer's contact person (a user row of kind Contact). Required for quotes.</summary>
		public int? BuyerContactUserId { get; set; }
		public DateOnly IssueDate { get; set; }
		/// <summary>Quotes only (required for them).</summary>
		public DateOnly? ExpiryDate { get; set; }
		/// <summary>A percent (7.5 means 7.5 %), copied from the seller's taxRate setting at create and never changed after.</summary>
		public decimal TaxRate { get; set; }
		public decimal Subtotal { get; set; }
		public decimal TaxAmount { get; set; }
		public decimal Total { get; set; }
		/// <summary>Shown to the buyer (print view).</summary>
		public string? CustomerNote { get; set; }
		/// <summary>Never printed.</summary>
		public string? InternalNote { get; set; }
		/// <summary>All types. Monthly total of the recurring lines (yearly lines divided by 12), not part of Subtotal or Total. 0 when there are none.</summary>
		public decimal RecurringMonthly { get; set; }
		/// <summary>Quotes only: true for a draft made by a customer through Quick Order.</summary>
		public bool IsCustomerRequest { get; set; }
		/// <summary>Quotes and orders: any sales tax is added on the invoice.</summary>
		public bool TaxLater { get; set; }

		// ---- Orders only (type 2): required for orders, null for every other type (CK_bill_document_order_fields). ----
		/// <summary>The quote the order came from (self reference). One order per quote (unique).</summary>
		public int? SourceQuoteId { get; set; }
		/// <summary>Percent copied from the buyer's account row at creation.</summary>
		public decimal? DiscountPercent { get; set; }
		public decimal? DiscountAmount { get; set; }
		public short? ShippingMethodId { get; set; }
		public decimal? ShippingCost { get; set; }
		public string? ShipToAddress { get; set; }
		/// <summary>A <see cref="BillingPaymentTerm"/> id.</summary>
		public short? PaymentTermId { get; set; }
		/// <summary>UTC. Set when an order is Completed or Cancelled.</summary>
		public DateTime? ClosedAt { get; set; }
		public int? ClosedByUserId { get; set; }
		public string? CancelReason { get; set; }

		// ---- Invoices only (type 3, item 15): null or default for every other type (CK_bill_document_invoice_only). ----
		/// <summary>The order an invoice was made from (self reference, unique). Null for a manual or recurring invoice.</summary>
		public int? SourceOrderId { get; set; }
		/// <summary>Issue date plus the term's days; set when the invoice is issued.</summary>
		public DateOnly? DueDate { get; set; }
		/// <summary>UTC; set when the invoice is issued.</summary>
		public DateTime? IssuedAt { get; set; }
		public int? IssuedByUserId { get; set; }
		/// <summary>A guarded running sum of the valid payments (reconcilable from bill_payment). Changed only in the payment's or the payment void's own transaction.</summary>
		public decimal PaidAmount { get; set; }
		/// <summary>Set once, when the invoice is closed: Total - PaidAmount.</summary>
		public decimal WrittenOffAmount { get; set; }
		public bool IsArchived { get; set; }
		/// <summary>First day of the month a recurring invoice bills. Set = the invoice came from the recurring run.</summary>
		public DateOnly? BilledMonth { get; set; }
		/// <summary>The buyer as it was when the invoice was issued (copies; null for a draft).</summary>
		public string? BuyerName { get; set; }
		public string? BuyerAddress { get; set; }
		public string? BuyerContactName { get; set; }
		public string? BuyerContactEmail { get; set; }

		public int CreatedByUserId { get; set; }
		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }
		/// <summary>The customer's purchase order number or numbers, as text; null when none.</summary>
		public string? PurchaseOrderNumber { get; set; }
		public DateTime LatestUpdate { get; set; }

		public List<BillingDocumentLine> Lines { get; set; } = [];
	}
}
