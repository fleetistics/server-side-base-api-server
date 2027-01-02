using Microsoft.EntityFrameworkCore;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		/// <summary>
		/// Item 15 (invoices): the two refs, the invoice statuses, the invoice columns, checks and keys of <c>bill_document</c>, and the payment, recurring charge, claim and event tables.
		/// Called after <c>createBillingOrdersModel</c>, which holds the final text of the two checks that item 15 replaced (CK_bill_document_sale_fields, CK_bill_document_status_by_type).
		/// </summary>
		private void createBillingInvoicesModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingPaymentMethod>(entity =>
			{
				entity.ToTable("bill_payment_method");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(InvoiceLimits.MethodName);
				entity.HasData(
					new BillingPaymentMethod { Id = BillingPaymentMethod.Check, Name = "Check" },
					new BillingPaymentMethod { Id = BillingPaymentMethod.Cash, Name = "Cash" },
					new BillingPaymentMethod { Id = BillingPaymentMethod.Ach, Name = "ACH / Bank transfer" },
					new BillingPaymentMethod { Id = BillingPaymentMethod.Card, Name = "Card (recorded by hand)" },
					new BillingPaymentMethod { Id = BillingPaymentMethod.Other, Name = "Other" },
					new BillingPaymentMethod { Id = BillingPaymentMethod.AccountCredit, Name = "Account credit" },
					new BillingPaymentMethod { Id = BillingPaymentMethod.Wire, Name = "Wire" },
					new BillingPaymentMethod { Id = BillingPaymentMethod.Return, Name = "Return" });
			});

			modelBuilder.Entity<BillingDocumentEventType>(entity =>
			{
				entity.ToTable("bill_document_event_type");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(InvoiceLimits.EventTypeName);
				entity.HasData(
					new BillingDocumentEventType { Id = BillingDocumentEventType.Created, Name = "Created" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.Issued, Name = "Issued" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.PaymentRecorded, Name = "Payment recorded" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.PaymentVoided, Name = "Payment voided" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.Voided, Name = "Voided" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.Closed, Name = "Closed" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.Archived, Name = "Archived" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.Unarchived, Name = "Unarchived" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.RefundRecorded, Name = "Refund recorded" },
					new BillingDocumentEventType { Id = BillingDocumentEventType.SalesTaxChanged, Name = "Sales tax changed" });
			});

			// A third HasData call adds to the rows of items 13 and 14.
			modelBuilder.Entity<BillingDocumentStatus>().HasData(
				new BillingDocumentStatus { Id = BillingDocumentStatus.Issued, Name = "Issued" },
				new BillingDocumentStatus { Id = BillingDocumentStatus.Void, Name = "Void" },
				new BillingDocumentStatus { Id = BillingDocumentStatus.Closed, Name = "Closed" });

			modelBuilder.Entity<BillingDocument>(entity =>
			{
				entity.ToTable("bill_document", t =>
				{
					var inv = BillingDocumentType.Invoice;
					var draft = BillingDocumentStatus.Draft;
					// Backstops for anything that writes around the service. Balance = Total - PaidAmount - WrittenOffAmount, never below 0.
					t.HasCheckConstraint("CK_bill_document_invoice_money",
						$"\"DocumentTypeId\" <> {inv} OR (\"PaidAmount\" >= 0 AND \"WrittenOffAmount\" >= 0 AND \"PaidAmount\" + \"WrittenOffAmount\" <= \"Total\")");
					t.HasCheckConstraint("CK_bill_document_invoice_only",
						$"\"DocumentTypeId\" = {inv} OR (\"PaidAmount\" = 0 AND \"WrittenOffAmount\" = 0 AND NOT \"IsArchived\" AND \"DueDate\" IS NULL AND \"IssuedAt\" IS NULL AND \"IssuedByUserId\" IS NULL AND \"BilledMonth\" IS NULL " +
						"AND \"BuyerName\" IS NULL AND \"BuyerAddress\" IS NULL AND \"BuyerContactName\" IS NULL AND \"BuyerContactEmail\" IS NULL)");
					t.HasCheckConstraint("CK_bill_document_invoice_state",
						$"\"DocumentTypeId\" <> {inv} " +
						$"OR (\"StatusId\" = {draft} AND \"IssuedAt\" IS NULL AND \"DueDate\" IS NULL AND \"IssuedByUserId\" IS NULL AND \"ClosedAt\" IS NULL AND \"ClosedByUserId\" IS NULL AND \"CancelReason\" IS NULL AND \"PaidAmount\" = 0 AND \"WrittenOffAmount\" = 0) " +
						$"OR (\"StatusId\" = {BillingDocumentStatus.Issued} AND \"IssuedAt\" IS NOT NULL AND \"IssuedByUserId\" IS NOT NULL AND \"DueDate\" IS NOT NULL AND \"DueDate\" >= \"IssueDate\" AND \"ClosedAt\" IS NULL AND \"ClosedByUserId\" IS NULL AND \"CancelReason\" IS NULL AND \"WrittenOffAmount\" = 0 AND \"Total\" > 0) " +
						$"OR (\"StatusId\" = {BillingDocumentStatus.Void} AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL AND \"CancelReason\" IS NOT NULL AND char_length(btrim(\"CancelReason\")) > 0 AND \"PaidAmount\" = 0 AND \"WrittenOffAmount\" = 0 AND (\"IssuedAt\" IS NULL OR \"DueDate\" IS NOT NULL)) " +
						$"OR (\"StatusId\" = {BillingDocumentStatus.Closed} AND \"IssuedAt\" IS NOT NULL AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL AND \"CancelReason\" IS NOT NULL AND char_length(btrim(\"CancelReason\")) > 0 AND \"WrittenOffAmount\" > 0 AND \"PaidAmount\" + \"WrittenOffAmount\" = \"Total\")");
					t.HasCheckConstraint("CK_bill_document_invoice_snapshot",
						"(\"IssuedAt\" IS NULL AND \"BuyerName\" IS NULL AND \"BuyerAddress\" IS NULL AND \"BuyerContactName\" IS NULL AND \"BuyerContactEmail\" IS NULL) " +
						"OR (\"IssuedAt\" IS NOT NULL AND \"BuyerName\" IS NOT NULL AND char_length(btrim(\"BuyerName\")) > 0)");
					t.HasCheckConstraint("CK_bill_document_invoice_source",
						"(\"SourceOrderId\" IS NULL OR \"BilledMonth\" IS NULL) AND (\"BilledMonth\" IS NULL OR EXTRACT(DAY FROM \"BilledMonth\") = 1)");
				});
				entity.Property(e => e.PaidAmount).HasPrecision(18, 2).HasDefaultValue(0m);
				entity.Property(e => e.WrittenOffAmount).HasPrecision(18, 2).HasDefaultValue(0m);
				entity.Property(e => e.IsArchived).HasDefaultValue(false);
				entity.Property(e => e.DueDate).HasColumnType("date");
				entity.Property(e => e.BilledMonth).HasColumnType("date");
				entity.Property(e => e.BuyerName).HasMaxLength(InvoiceLimits.BuyerName);
				entity.Property(e => e.BuyerAddress).HasMaxLength(InvoiceLimits.BuyerAddress);
				entity.Property(e => e.BuyerContactName).HasMaxLength(InvoiceLimits.BuyerContactName);
				entity.Property(e => e.BuyerContactEmail).HasMaxLength(InvoiceLimits.BuyerContactEmail);
				// The double-invoice backstop, the "invoice of this order" join and the FK index. Nulls repeat. A hit is mapped to OrderAlreadyInvoiced.
				entity.HasIndex(e => e.SourceOrderId).IsUnique().HasDatabaseName("UX_bill_document_source_order");
				entity.HasIndex(e => e.IssuedByUserId).HasDatabaseName("IX_bill_document_IssuedByUserId");
				// The open invoices only: balance, past due and at risk read this, whatever the history. A query uses it only when it repeats the filter verbatim (BillingBalanceReader).
				entity.HasIndex(e => new { e.SellerCompanyId, e.BuyerCompanyId, e.DueDate }).HasDatabaseName("IX_bill_document_open_invoice")
					.HasFilter("\"DocumentTypeId\" = 3 AND \"StatusId\" = 8 AND \"PaidAmount\" + \"WrittenOffAmount\" < \"Total\"");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.SourceOrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.IssuedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingPayment>(entity =>
			{
				entity.ToTable("bill_payment", t =>
				{
					t.HasCheckConstraint("CK_bill_payment_amount", "\"Amount\" > 0");
					t.HasCheckConstraint("CK_bill_payment_void",
						"(NOT \"IsVoid\" AND \"VoidedAt\" IS NULL AND \"VoidedByUserId\" IS NULL AND \"VoidReason\" IS NULL) " +
						"OR (\"IsVoid\" AND \"VoidedAt\" IS NOT NULL AND \"VoidedByUserId\" IS NOT NULL AND \"VoidReason\" IS NOT NULL AND char_length(btrim(\"VoidReason\")) > 0)");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Number).HasMaxLength(QuoteLimits.Number);
				entity.Property(e => e.Amount).HasPrecision(18, 2);
				entity.Property(e => e.PaymentDate).HasColumnType("date");
				entity.Property(e => e.Reference).HasMaxLength(InvoiceLimits.PaymentReference);
				entity.Property(e => e.Note).HasMaxLength(InvoiceLimits.PaymentNote);
				entity.Property(e => e.VoidReason).HasMaxLength(InvoiceLimits.Reason);
				entity.Property(e => e.IsVoid).HasDefaultValue(false);
				entity.HasIndex(e => new { e.SellerCompanyId, e.Number }).IsUnique().HasDatabaseName("UX_bill_payment_number");
				entity.HasIndex(e => e.InvoiceId).HasDatabaseName("IX_bill_payment_invoice");
				entity.HasIndex(e => new { e.SellerCompanyId, e.BuyerCompanyId, e.PaymentDate }).HasDatabaseName("IX_bill_payment_buyer_date");
				entity.HasIndex(e => new { e.SellerCompanyId, e.PaymentDate }).HasDatabaseName("IX_bill_payment_seller_date");
				entity.HasIndex(e => e.BuyerCompanyId).HasDatabaseName("IX_bill_payment_BuyerCompanyId");
				entity.HasIndex(e => e.MethodId).HasDatabaseName("IX_bill_payment_MethodId");
				entity.HasIndex(e => e.VoidedByUserId).HasDatabaseName("IX_bill_payment_VoidedByUserId");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_bill_payment_CreatedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.BuyerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingPaymentMethod>().WithMany().HasForeignKey(e => e.MethodId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.VoidedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingPaymentDetail>(entity =>
			{
				entity.ToTable("bill_payment_detail", t => t.HasCheckConstraint("CK_bill_payment_detail_Last4", "\"Last4\" IS NULL OR \"Last4\" ~ '^[0-9]{4}$'"));
				entity.HasKey(e => e.PaymentId);
				entity.Property(e => e.PaymentId).ValueGeneratedNever();
				entity.Property(e => e.CardBrand).HasMaxLength(30);
				entity.Property(e => e.Last4).HasMaxLength(4);
				entity.Property(e => e.AuthorizationCode).HasMaxLength(40);
				entity.Property(e => e.TraceNumber).HasMaxLength(60);
				entity.Property(e => e.BankName).HasMaxLength(100);
				entity.Property(e => e.CheckNumber).HasMaxLength(12);
				entity.Property(e => e.CheckDate).HasColumnType("date");
				entity.Property(e => e.ReceiptNumber).HasMaxLength(40);
				entity.HasOne<BillingPayment>().WithOne().HasForeignKey<BillingPaymentDetail>(e => e.PaymentId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingRecurringCharge>(entity =>
			{
				entity.ToTable("bill_recurring_charge", t =>
				{
					t.HasCheckConstraint("CK_bill_recurring_charge_amount", "\"MonthlyAmount\" >= 0 AND \"Quantity\" > 0");
					t.HasCheckConstraint("CK_bill_recurring_charge_months",
						"EXTRACT(DAY FROM \"StartMonth\") = 1 AND (\"StoppedFrom\" IS NULL OR (EXTRACT(DAY FROM \"StoppedFrom\") = 1 AND \"StoppedFrom\" >= \"StartMonth\"))");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Sku).HasMaxLength(ProductLimits.Sku);
				entity.Property(e => e.Name).HasMaxLength(ProductLimits.Name);
				entity.Property(e => e.Unit).HasMaxLength(ProductLimits.Unit);
				entity.Property(e => e.Quantity).HasPrecision(12, 2);
				entity.Property(e => e.MonthlyAmount).HasPrecision(18, 2);
				entity.Property(e => e.StartMonth).HasColumnType("date");
				entity.Property(e => e.StoppedFrom).HasColumnType("date");
				// The double-creation backstop of a completed order: one charge per order line.
				entity.HasIndex(e => e.OrderLineId).IsUnique().HasDatabaseName("UX_bill_recurring_charge_order_line");
				entity.HasIndex(e => new { e.SellerCompanyId, e.BuyerCompanyId }).HasDatabaseName("IX_bill_recurring_charge_buyer");
				entity.HasIndex(e => e.OrderId).HasDatabaseName("IX_bill_recurring_charge_order");
				entity.HasIndex(e => e.BuyerCompanyId).HasDatabaseName("IX_bill_recurring_charge_BuyerCompanyId");
				entity.HasIndex(e => e.BuyerContactUserId).HasDatabaseName("IX_bill_recurring_charge_BuyerContactUserId");
				entity.HasIndex(e => e.ProductId).HasDatabaseName("IX_bill_recurring_charge_ProductId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.BuyerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.BuyerContactUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocumentLine>().WithMany().HasForeignKey(e => e.OrderLineId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingRecurringChargeMonth>(entity =>
			{
				entity.ToTable("bill_recurring_charge_month", t =>
				{
					t.HasCheckConstraint("CK_bill_recurring_charge_month_day", "EXTRACT(DAY FROM \"Month\") = 1");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Month).HasColumnType("date");
				// The backstop of the recurring run: a month of a charge is claimed once.
				entity.HasIndex(e => new { e.ChargeId, e.Month }).IsUnique().HasDatabaseName("UX_bill_recurring_charge_month");
				entity.HasIndex(e => e.InvoiceId).HasDatabaseName("IX_bill_recurring_charge_month_invoice");
				entity.HasOne<BillingRecurringCharge>().WithMany().HasForeignKey(e => e.ChargeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingDocumentEvent>(entity =>
			{
				entity.ToTable("bill_document_event");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Amount).HasPrecision(18, 2);
				entity.Property(e => e.Note).HasMaxLength(InvoiceLimits.EventNote);
				entity.HasIndex(e => new { e.DocumentId, e.Id }).HasDatabaseName("IX_bill_document_event_document");
				entity.HasIndex(e => e.EventTypeId).HasDatabaseName("IX_bill_document_event_EventTypeId");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_bill_document_event_UserId");
				entity.HasIndex(e => e.PaymentId).HasDatabaseName("IX_bill_document_event_PaymentId");
				// Cascade: the log is owned by the document, like its lines (documents are never deleted).
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<BillingDocumentEventType>().WithMany().HasForeignKey(e => e.EventTypeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingPayment>().WithMany().HasForeignKey(e => e.PaymentId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
