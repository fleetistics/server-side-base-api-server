using db_model.BillingManagement;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingSalesModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingSalesQuote>(entity =>
			{
				entity.ToTable("bill_sales_quote", t => t.HasCheckConstraint("CK_bill_sales_quote_credit", "\"CreditAmount\" >= 0"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ShipToAddress).HasMaxLength(OrderLimits.ShipToAddress);
				entity.Property(e => e.CreditAmount).HasPrecision(12, 2);
				entity.Property(e => e.PaymentMethods).HasDefaultValueSql("'{}'");
				entity.Property(e => e.EmailedTo).HasMaxLength(SalesQuoteLimits.Email);
				entity.Property(e => e.CloseReason).HasMaxLength(SalesQuoteLimits.CloseReason);
				entity.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("UX_bill_sales_quote_DocumentId");
				entity.HasIndex(e => e.PaymentTermId).HasDatabaseName("IX_bill_sales_quote_PaymentTermId");
				entity.HasIndex(e => e.SentByUserId).HasDatabaseName("IX_bill_sales_quote_SentByUserId");
				entity.HasIndex(e => e.ClosedByUserId).HasDatabaseName("IX_bill_sales_quote_ClosedByUserId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingPaymentTerm>().WithMany().HasForeignKey(e => e.PaymentTermId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SentByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ClosedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingSalesLine>(entity =>
			{
				entity.ToTable("bill_sales_line");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.SectionName).HasMaxLength(200);
				entity.Property(e => e.Group).HasMaxLength(200);
				entity.Property(e => e.PartNumber).HasMaxLength(200);
				entity.Property(e => e.ListPrice).HasPrecision(12, 2);
				entity.HasIndex(e => e.LineId).IsUnique().HasDatabaseName("UX_bill_sales_line_LineId");
				// The description of a line goes with the line.
				entity.HasOne<BillingDocumentLine>().WithMany().HasForeignKey(e => e.LineId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<BillingQuoteRevision>(entity =>
			{
				entity.ToTable("bill_quote_revision");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Message).HasMaxLength(SalesQuoteLimits.Message);
				entity.Property(e => e.Sha256).HasMaxLength(SalesQuoteLimits.Sha256);
				entity.HasIndex(e => new { e.DocumentId, e.RevisionNo }).IsUnique().HasDatabaseName("UX_bill_quote_revision_number");
				entity.HasIndex(e => e.SentByUserId).HasDatabaseName("IX_bill_quote_revision_SentByUserId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SentByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingQuoteSignature>(entity =>
			{
				entity.ToTable("bill_quote_signature");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.SignerName).HasMaxLength(SalesQuoteLimits.SignerName);
				entity.Property(e => e.IpAddress).HasMaxLength(SalesQuoteLimits.IpAddress);
				entity.Property(e => e.SignerTitle).HasMaxLength(OrderCareLimits.SignerTitle);
				entity.Property(e => e.UserAgent).HasMaxLength(OrderCareLimits.UserAgent);
				entity.Property(e => e.Sha256).HasMaxLength(SalesQuoteLimits.Sha256);
				entity.Property(e => e.PurchaseOrderNumber).HasMaxLength(QuotePayMethod.PurchaseOrderNumber);
				entity.Property(e => e.PurchaseOrderLimit).HasPrecision(12, 2);
				entity.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("UX_bill_quote_signature_DocumentId");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_bill_quote_signature_UserId");
				entity.HasIndex(e => e.TermsVersionId).HasDatabaseName("IX_bill_quote_signature_TermsVersionId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingTermsVersion>().WithMany().HasForeignKey(e => e.TermsVersionId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingOrderLineProgress>(entity =>
			{
				entity.ToTable("bill_order_line_progress");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Carrier).HasMaxLength(SalesQuoteLimits.Carrier);
				entity.Property(e => e.TrackingNumber).HasMaxLength(SalesQuoteLimits.TrackingNumber);
				entity.HasIndex(e => e.LineId).IsUnique().HasDatabaseName("UX_bill_order_line_progress_LineId");
				entity.HasIndex(e => e.UpdatedByUserId).HasDatabaseName("IX_bill_order_line_progress_UpdatedByUserId");
				entity.HasOne<BillingDocumentLine>().WithMany().HasForeignKey(e => e.LineId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
