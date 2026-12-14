using Microsoft.EntityFrameworkCore;
using db_model.BillingManagement;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		/// <summary>Item 14 (orders): the two refs, the order statuses, and the order columns, checks and keys of item 13's document tables. Called after <c>createBillingDocumentsModel</c>.</summary>
		private void createBillingOrdersModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingPaymentTerm>(entity =>
			{
				entity.ToTable("bill_payment_term");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(OrderLimits.PaymentTermName);
				entity.HasData(
					new BillingPaymentTerm { Id = BillingPaymentTerm.DueOnReceipt, Name = "Due on receipt" },
					new BillingPaymentTerm { Id = BillingPaymentTerm.Net15, Name = "Net 15" },
					new BillingPaymentTerm { Id = BillingPaymentTerm.Net30, Name = "Net 30" },
					new BillingPaymentTerm { Id = BillingPaymentTerm.Net45, Name = "Net 45" },
					new BillingPaymentTerm { Id = BillingPaymentTerm.Net60, Name = "Net 60" });
			});

			modelBuilder.Entity<BillingShippingMethod>(entity =>
			{
				entity.ToTable("bill_shipping_method");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(OrderLimits.PaymentTermName);
				entity.HasData(
					new BillingShippingMethod { Id = BillingShippingMethod.Ground, Name = "Ground" },
					new BillingShippingMethod { Id = BillingShippingMethod.TwoDay, Name = "2-Day" },
					new BillingShippingMethod { Id = BillingShippingMethod.Overnight, Name = "Overnight" },
					new BillingShippingMethod { Id = BillingShippingMethod.Pickup, Name = "Pickup" });
			});

			// A second HasData call adds to item 13's rows of the same entity.
			modelBuilder.Entity<BillingDocumentStatus>().HasData(
				new BillingDocumentStatus { Id = BillingDocumentStatus.Open, Name = "Open" },
				new BillingDocumentStatus { Id = BillingDocumentStatus.Completed, Name = "Completed" },
				new BillingDocumentStatus { Id = BillingDocumentStatus.Cancelled, Name = "Cancelled" });

			modelBuilder.Entity<BillingDocument>(entity =>
			{
				entity.ToTable("bill_document", t =>
				{
					var order = BillingDocumentType.Order;
					// Item 15 replaced this check (was CK_bill_document_order_fields) so that invoices (type 3) may use the same columns; the order branch is item 14's text.
					var invoice = BillingDocumentType.Invoice;
					t.HasCheckConstraint("CK_bill_document_sale_fields",
						$"(\"DocumentTypeId\" = {order} AND \"SourceQuoteId\" IS NOT NULL AND \"DiscountPercent\" IS NOT NULL AND \"DiscountPercent\" BETWEEN 0 AND 100 AND \"DiscountAmount\" IS NOT NULL AND \"DiscountAmount\" >= 0 " +
						"AND \"ShippingCost\" IS NOT NULL AND \"ShippingCost\" >= 0 AND \"PaymentTermId\" IS NOT NULL AND \"SourceOrderId\" IS NULL) " +
						$"OR (\"DocumentTypeId\" = {invoice} AND \"SourceQuoteId\" IS NULL AND \"ExpiryDate\" IS NULL AND \"PaymentTermId\" IS NOT NULL AND \"DiscountPercent\" IS NOT NULL AND \"DiscountPercent\" BETWEEN 0 AND 100 " +
						"AND \"DiscountAmount\" IS NOT NULL AND \"DiscountAmount\" >= 0 AND \"ShippingCost\" IS NOT NULL AND \"ShippingCost\" >= 0) " +
						$"OR (\"DocumentTypeId\" NOT IN ({order}, {invoice}) AND \"SourceQuoteId\" IS NULL AND \"SourceOrderId\" IS NULL AND \"DiscountPercent\" IS NULL AND \"DiscountAmount\" IS NULL AND \"ShippingMethodId\" IS NULL AND \"ShippingCost\" IS NULL AND \"ShipToAddress\" IS NULL AND \"PaymentTermId\" IS NULL)");
					t.HasCheckConstraint("CK_bill_document_order_close",
						$"\"DocumentTypeId\" <> {order} " +
						$"OR (\"StatusId\" = {BillingDocumentStatus.Open} AND \"ClosedAt\" IS NULL AND \"ClosedByUserId\" IS NULL AND \"CancelReason\" IS NULL) " +
						$"OR (\"StatusId\" = {BillingDocumentStatus.Completed} AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL AND \"CancelReason\" IS NULL) " +
						$"OR (\"StatusId\" = {BillingDocumentStatus.Cancelled} AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL AND \"CancelReason\" IS NOT NULL AND char_length(btrim(\"CancelReason\")) > 0)");
					t.HasCheckConstraint("CK_bill_document_status_by_type",
						$"(\"DocumentTypeId\" = {BillingDocumentType.Quote} AND \"StatusId\" BETWEEN {BillingDocumentStatus.Draft} AND {BillingDocumentStatus.Declined}) " +
						$"OR (\"DocumentTypeId\" = {order} AND \"StatusId\" BETWEEN {BillingDocumentStatus.Open} AND {BillingDocumentStatus.Cancelled}) " +
						$"OR (\"DocumentTypeId\" = {invoice} AND \"StatusId\" IN ({BillingDocumentStatus.Draft}, {BillingDocumentStatus.Issued}, {BillingDocumentStatus.Void}, {BillingDocumentStatus.Closed})) OR \"DocumentTypeId\" > {invoice}");
					t.HasCheckConstraint("CK_bill_document_customer_request", $"NOT \"IsCustomerRequest\" OR \"DocumentTypeId\" = {BillingDocumentType.Quote}");
					t.HasCheckConstraint("CK_bill_document_recurring", "\"RecurringMonthly\" >= 0");
				});
				entity.Property(e => e.DiscountPercent).HasPrecision(5, 2);
				entity.Property(e => e.DiscountAmount).HasPrecision(18, 2);
				entity.Property(e => e.ShippingCost).HasPrecision(18, 2);
				entity.Property(e => e.RecurringMonthly).HasPrecision(18, 2).HasDefaultValue(0m);
				entity.Property(e => e.IsCustomerRequest).HasDefaultValue(false);
				entity.Property(e => e.ShipToAddress).HasMaxLength(OrderLimits.ShipToAddress);
				entity.Property(e => e.CancelReason).HasMaxLength(OrderLimits.CancelReason);
				// The double-convert backstop, the "order of this quote" join and the FK index. Nulls repeat. A hit is mapped to QuoteStatusChanged.
				entity.HasIndex(e => e.SourceQuoteId).IsUnique().HasDatabaseName("UX_bill_document_source_quote");
				entity.HasIndex(e => e.ClosedByUserId).HasDatabaseName("IX_bill_document_ClosedByUserId");
				entity.HasIndex(e => e.ShippingMethodId).HasDatabaseName("IX_bill_document_ShippingMethodId");
				entity.HasIndex(e => e.PaymentTermId).HasDatabaseName("IX_bill_document_PaymentTermId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.SourceQuoteId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingShippingMethod>().WithMany().HasForeignKey(e => e.ShippingMethodId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingPaymentTerm>().WithMany().HasForeignKey(e => e.PaymentTermId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ClosedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingDocumentLine>(entity =>
			{
				entity.Property(e => e.IsRecurring).HasDefaultValue(false);
			});
		}
	}
}
