using System.ComponentModel.DataAnnotations;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>What the caller's company has from one seller, what it owes and what comes next. Read only.</summary>
	public class PurchaseAccountDto
	{
		public required int SellerCompanyId { get; set; }
		public required string SellerName { get; set; }
		/// <summary>The caller's company name, for the receipt.</summary>
		public required string BuyerName { get; set; }
		/// <summary>The earliest of the seller's contact link, the first order and the first visible invoice; null when there is none.</summary>
		public DateOnly? CustomerSince { get; set; }
		/// <summary>active, suspended or archived.</summary>
		public required string Status { get; set; }
		/// <summary>The active charges, as the subscription shows them.</summary>
		public required List<PurchaseChargeDto> Plans { get; set; }
		public required decimal MonthlyTotal { get; set; }
		/// <summary>Null when nothing is due, now or later.</summary>
		public PurchaseNextInvoiceDto? NextInvoice { get; set; }
		public string? ContactName { get; set; }
		public string? ContactEmail { get; set; }
		public string? Address { get; set; }
		/// <summary>From the billing contact only.</summary>
		public string? ContactPhone { get; set; }
		public string? PurchaseOrderNumber { get; set; }
		/// <summary>Where to pay this seller; null when it entered nothing.</summary>
		public InvoiceRemitToDto? RemitTo { get; set; }
		/// <summary>The newest payment that is neither void nor account credit; null when there is none.</summary>
		public PurchaseLastPaymentDto? LastPayment { get; set; }
		public required string PaymentTermName { get; set; }
		public required bool TaxExempt { get; set; }
		public required decimal OpenBalance { get; set; }
		/// <summary>The part of the open balance due before the seller's today.</summary>
		public required decimal OverdueAmount { get; set; }
		public required int OpenInvoiceCount { get; set; }
		/// <summary>The oldest due first, at most 50.</summary>
		public required List<PurchaseOpenInvoiceDto> OpenInvoices { get; set; }
		/// <summary>The seller's sales quotes the caller's quote list shows as sent.</summary>
		public required int QuotesToSign { get; set; }
	}

	/// <summary>What the recurring run would bill next, before tax. The seller's invoice decides.</summary>
	public class PurchaseNextInvoiceDto
	{
		/// <summary>The first day of the month billed.</summary>
		public required DateOnly Month { get; set; }
		/// <summary>True when that is the seller's current month and it is not billed yet.</summary>
		public required bool IsCurrentMonth { get; set; }
		public required decimal Amount { get; set; }
		public required int InvoiceCount { get; set; }
		public required List<PurchaseNextLineDto> Lines { get; set; }
	}

	public class PurchaseNextLineDto
	{
		public required string Name { get; set; }
		public string? Description { get; set; }
		public required decimal Amount { get; set; }
	}

	public class PurchaseOpenInvoiceDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required DateOnly IssueDate { get; set; }
		public required DateOnly DueDate { get; set; }
		public required decimal Total { get; set; }
		public required decimal Balance { get; set; }
		/// <summary>0 when not past due.</summary>
		public required int DaysOverdue { get; set; }
	}

	public class PurchaseLastPaymentDto
	{
		public required DateOnly PaymentDate { get; set; }
		public required decimal Amount { get; set; }
	}

	/// <summary>Which payments: one seller, one calendar year or all.</summary>
	public class PurchasePaymentExportQuery : PurchaseSellerQuery
	{
		[Range(2000, 2100, ErrorMessage = "Year must be between 2000 and 2100.")]
		public int? Year { get; set; }
	}

	public class PurchasePaymentsQuery : PurchasePaymentExportQuery
	{
		[Range(1, int.MaxValue, ErrorMessage = "Page must be 1 or more.")]
		public int Page { get; set; } = 1;
		[Range(1, InvoiceLimits.MaxPageSize, ErrorMessage = "PageSize must be between 1 and 100.")]
		public int PageSize { get; set; } = InvoiceLimits.DefaultPageSize;
	}

	/// <summary>The caller's payments to one seller on visible invoices, newest first.</summary>
	public class PurchasePaymentListDto
	{
		public required List<PurchaseAccountPaymentDto> Items { get; set; }
		public required int TotalMatching { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
		/// <summary>Money received over all pages of the chosen year: void payments and account credit are not counted.</summary>
		public required decimal Received { get; set; }
		/// <summary>The years that have payments, newest first, whatever the filter.</summary>
		public required List<int> Years { get; set; }
	}

	public class PurchaseAccountPaymentDto
	{
		public required int Id { get; set; }
		public required string Number { get; set; }
		public required DateOnly PaymentDate { get; set; }
		public required decimal Amount { get; set; }
		public required string MethodName { get; set; }
		public required int InvoiceId { get; set; }
		public required string InvoiceNumber { get; set; }
		public required bool IsVoid { get; set; }
		public required bool IsCredit { get; set; }
		/// <summary>Received, Void, or Credit for account credit (not money received).</summary>
		public required string Status { get; set; }
		/// <summary>Neither void nor account credit.</summary>
		public required bool HasReceipt { get; set; }
	}
}
