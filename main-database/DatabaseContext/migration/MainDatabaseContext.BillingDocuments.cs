using Microsoft.EntityFrameworkCore;
using db_model.Companies;
using db_model.BillingManagement;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingDocumentsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingDocumentType>(entity =>
			{
				entity.ToTable("bill_document_type");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.Property(e => e.Prefix).HasMaxLength(5);
				entity.HasIndex(e => e.Prefix).IsUnique().HasDatabaseName("UX_bill_document_type_prefix");
				entity.HasData(
					new BillingDocumentType { Id = BillingDocumentType.Quote, Name = "Quote", Prefix = "Q" },
					new BillingDocumentType { Id = BillingDocumentType.Order, Name = "Order", Prefix = "SO" },
					new BillingDocumentType { Id = BillingDocumentType.Invoice, Name = "Invoice", Prefix = "INV" },
					new BillingDocumentType { Id = BillingDocumentType.Payment, Name = "Payment", Prefix = "PAY" },
					new BillingDocumentType { Id = BillingDocumentType.PurchaseOrder, Name = "Purchase order", Prefix = "PO" });
			});

			modelBuilder.Entity<BillingDocumentStatus>(entity =>
			{
				entity.ToTable("bill_document_status");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new BillingDocumentStatus { Id = BillingDocumentStatus.Draft, Name = "Draft" },
					new BillingDocumentStatus { Id = BillingDocumentStatus.Sent, Name = "Sent" },
					new BillingDocumentStatus { Id = BillingDocumentStatus.Accepted, Name = "Accepted" },
					new BillingDocumentStatus { Id = BillingDocumentStatus.Declined, Name = "Declined" });
			});

			modelBuilder.Entity<BillingDocumentContext>(entity =>
			{
				entity.ToTable("bill_document_context");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(new BillingDocumentContext { Id = BillingDocumentContext.Platform, Name = "Platform" }, new BillingDocumentContext { Id = BillingDocumentContext.Job, Name = "Job" },
					new BillingDocumentContext { Id = BillingDocumentContext.Sales, Name = "Sales" });
			});

			modelBuilder.Entity<BillingDocument>(entity =>
			{
				entity.ToTable("bill_document", t =>
				{
					// Backstops for anything that writes around the service; the service's rules are the real check.
					t.HasCheckConstraint("CK_bill_document_totals", "\"Subtotal\" >= 0 AND \"TaxAmount\" >= 0 AND \"Total\" = \"Subtotal\" - COALESCE(\"DiscountAmount\", 0) + COALESCE(\"ShippingCost\", 0) + \"TaxAmount\"");
					t.HasCheckConstraint("CK_bill_document_tax_rate", "\"TaxRate\" >= 0 AND \"TaxRate\" < 100");
					t.HasCheckConstraint("CK_bill_document_expiry_order", "\"ExpiryDate\" IS NULL OR \"ExpiryDate\" >= \"IssueDate\"");
					t.HasCheckConstraint("CK_bill_document_quote_fields", $"\"DocumentTypeId\" <> {BillingDocumentType.Quote} OR (\"ExpiryDate\" IS NOT NULL AND \"BuyerContactUserId\" IS NOT NULL)");
					t.HasCheckConstraint("CK_bill_document_number_not_blank", "char_length(btrim(\"Number\")) > 0");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Number).HasMaxLength(QuoteLimits.Number);
				entity.Property(e => e.TaxRate).HasPrecision(6, 3);
				entity.Property(e => e.Subtotal).HasPrecision(18, 2);
				entity.Property(e => e.TaxAmount).HasPrecision(18, 2);
				entity.Property(e => e.Total).HasPrecision(18, 2);
				entity.Property(e => e.CustomerNote).HasMaxLength(QuoteLimits.Notes);
				entity.Property(e => e.InternalNote).HasMaxLength(QuoteLimits.Notes);
				entity.Property(e => e.IssueDate).HasColumnType("date");
				entity.Property(e => e.ExpiryDate).HasColumnType("date");
				// The backstop of the number service. It starts with the seller, so it also serves the seller FK. Not mapped to an outcome: a hit is a 500.
				entity.HasIndex(e => new { e.SellerCompanyId, e.DocumentTypeId, e.Number }).IsUnique().HasDatabaseName("UX_bill_document_number");
				entity.HasIndex(e => new { e.SellerCompanyId, e.DocumentTypeId, e.IssueDate }).HasDatabaseName("IX_bill_document_list");
				entity.HasIndex(e => e.BuyerCompanyId).HasDatabaseName("IX_bill_document_BuyerCompanyId");
				entity.HasIndex(e => e.BuyerContactUserId).HasDatabaseName("IX_bill_document_BuyerContactUserId");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_bill_document_CreatedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.BuyerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.BuyerContactUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocumentType>().WithMany().HasForeignKey(e => e.DocumentTypeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocumentStatus>().WithMany().HasForeignKey(e => e.StatusId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocumentContext>().WithMany().HasForeignKey(e => e.ContextId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingDocumentLine>(entity =>
			{
				entity.ToTable("bill_document_line", t =>
				{
					t.HasCheckConstraint("CK_bill_document_line_quantity", "\"Quantity\" > 0");
					t.HasCheckConstraint("CK_bill_document_line_price", "\"UnitPrice\" >= 0");
					t.HasCheckConstraint("CK_bill_document_line_amount", "\"LineAmount\" = round(\"Quantity\" * \"UnitPrice\", 2)");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Sku).HasMaxLength(ProductLimits.Sku);
				entity.Property(e => e.Name).HasMaxLength(ProductLimits.Name);
				entity.Property(e => e.Description).HasMaxLength(QuoteLimits.LineDescription);
				entity.Property(e => e.Unit).HasMaxLength(ProductLimits.Unit);
				entity.Property(e => e.Quantity).HasPrecision(12, 2);
				entity.Property(e => e.UnitPrice).HasPrecision(12, 2);
				entity.Property(e => e.LineAmount).HasPrecision(18, 2);
				// Not deferrable: the service deletes the old lines before it adds the new ones.
				entity.HasIndex(e => new { e.DocumentId, e.Position }).IsUnique().HasDatabaseName("UX_bill_document_line_position");
				entity.HasIndex(e => e.ProductId).HasDatabaseName("IX_bill_document_line_ProductId");
				// Cascade: the lines are owned by the document and mean nothing without it (documents are never deleted).
				entity.HasOne<BillingDocument>().WithMany(d => d.Lines).HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<DocumentCounter>(entity =>
			{
				entity.ToTable("bill_document_counter", t =>
				{
					t.HasCheckConstraint("CK_bill_document_counter_last", "\"LastNumber\" >= 1");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// The conflict target of the number service's upsert; it also serves the seller FK.
				entity.HasIndex(e => new { e.SellerCompanyId, e.DocumentTypeId, e.Year }).IsUnique().HasDatabaseName("UX_bill_document_counter_key");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocumentType>().WithMany().HasForeignKey(e => e.DocumentTypeId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
