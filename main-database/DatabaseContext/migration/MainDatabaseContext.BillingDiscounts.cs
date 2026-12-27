using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingDiscountsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingPromotionCode>(entity =>
			{
				entity.ToTable("bill_promotion_code", t =>
				{
					t.HasCheckConstraint("CK_bill_promotion_code_value", $"\"Value\" > 0 AND (\"KindId\" <> {PromotionKind.Percent} OR \"Value\" <= 100)");
					t.HasCheckConstraint("CK_bill_promotion_code_dates", "\"EndDate\" >= \"StartDate\"");
					t.HasCheckConstraint("CK_bill_promotion_code_uses", "\"MaxUses\" IS NULL OR \"MaxUses\" > 0");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Code).HasMaxLength(DiscountLimits.Code);
				entity.Property(e => e.Value).HasPrecision(12, 2);
				entity.Property(e => e.Note).HasMaxLength(DiscountLimits.Note);
				entity.HasIndex(e => new { e.SellerCompanyId, e.Code }).IsUnique().HasDatabaseName("UX_bill_promotion_code_code");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_bill_promotion_code_CreatedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingPromotionCodeSection>(entity =>
			{
				entity.ToTable("bill_promotion_code_section");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.PromotionCodeId, e.SectionId }).IsUnique().HasDatabaseName("UX_bill_promotion_code_section");
				entity.HasIndex(e => e.SectionId).HasDatabaseName("IX_bill_promotion_code_section_SectionId");
				entity.HasOne<BillingPromotionCode>().WithMany().HasForeignKey(e => e.PromotionCodeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingCatalogSection>().WithMany().HasForeignKey(e => e.SectionId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingDocumentPromotion>(entity =>
			{
				entity.ToTable("bill_document_promotion");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("UX_bill_document_promotion_DocumentId");
				entity.HasIndex(e => e.PromotionCodeId).HasDatabaseName("IX_bill_document_promotion_PromotionCodeId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingPromotionCode>().WithMany().HasForeignKey(e => e.PromotionCodeId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingAccountCredit>(entity =>
			{
				entity.ToTable("bill_account_credit", t => t.HasCheckConstraint("CK_bill_account_credit_amount", "\"Amount\" > 0"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Amount).HasPrecision(12, 2);
				entity.Property(e => e.Reason).HasMaxLength(DiscountLimits.Reason);
				entity.Property(e => e.VoidReason).HasMaxLength(DiscountLimits.Reason);
				entity.HasIndex(e => new { e.SellerCompanyId, e.Number }).IsUnique().HasDatabaseName("UX_bill_account_credit_number");
				entity.HasIndex(e => e.BuyerCompanyId).HasDatabaseName("IX_bill_account_credit_BuyerCompanyId");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_bill_account_credit_CreatedByUserId");
				entity.HasIndex(e => e.VoidedByUserId).HasDatabaseName("IX_bill_account_credit_VoidedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.BuyerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.VoidedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingAccountCreditEntry>(entity =>
			{
				entity.ToTable("bill_account_credit_entry", t => t.HasCheckConstraint("CK_bill_account_credit_entry_amount", "\"Amount\" > 0"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Amount).HasPrecision(12, 2);
				entity.HasIndex(e => e.CreditId).HasDatabaseName("IX_bill_account_credit_entry_CreditId");
				entity.HasIndex(e => e.DocumentId).HasDatabaseName("IX_bill_account_credit_entry_DocumentId");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_bill_account_credit_entry_CreatedByUserId");
				entity.HasOne<BillingAccountCredit>().WithMany().HasForeignKey(e => e.CreditId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
