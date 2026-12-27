using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingCatalogModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingCatalogSection>(entity =>
			{
				entity.ToTable("bill_catalog_section");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(CatalogLimits.SectionName);
				entity.Property(e => e.Description).HasMaxLength(CatalogLimits.SectionDescription);
				entity.HasIndex(e => e.SellerCompanyId).HasDatabaseName("IX_bill_catalog_section_SellerCompanyId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingProductDetail>(entity =>
			{
				entity.ToTable("bill_product_detail", t =>
				{
					t.HasCheckConstraint("CK_bill_product_detail_cost", FormattableString.Invariant($"\"Cost\" IS NULL OR (\"Cost\" >= 0 AND \"Cost\" <= {ProductLimits.MaxPrice:0.00})"));
					t.HasCheckConstraint("CK_bill_product_detail_delivery", $"\"DeliveryId\" IS NULL OR \"DeliveryId\" IN ({CatalogDelivery.OwnStock}, {CatalogDelivery.Supplier})");
					t.HasCheckConstraint("CK_bill_product_detail_start_days", $"\"StartDays\" BETWEEN 0 AND {CatalogLimits.MaxStartDays}");
					t.HasCheckConstraint("CK_bill_product_detail_months", $"\"AgreementMonths\" IS NULL OR \"AgreementMonths\" BETWEEN 1 AND {CatalogLimits.MaxAgreementMonths}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Group).HasMaxLength(CatalogLimits.Group);
				entity.Property(e => e.PartNumber).HasMaxLength(CatalogLimits.PartNumber);
				entity.Property(e => e.SupplierPartNumber).HasMaxLength(CatalogLimits.PartNumber);
				entity.Property(e => e.CheckNote).HasMaxLength(CatalogLimits.CheckNote);
				entity.Property(e => e.Cost).HasPrecision(12, 2);
				entity.HasIndex(e => e.ProductId).IsUnique().HasDatabaseName("UX_bill_product_detail_ProductId");
				entity.HasIndex(e => e.SectionId).HasDatabaseName("IX_bill_product_detail_SectionId");
				entity.HasIndex(e => e.RequiredProductId).HasDatabaseName("IX_bill_product_detail_RequiredProductId");
				entity.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Product>().WithMany().HasForeignKey(e => e.RequiredProductId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingCatalogSection>().WithMany().HasForeignKey(e => e.SectionId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingProductPriceChange>(entity =>
			{
				entity.ToTable("bill_product_price_change");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.OldPrice).HasPrecision(12, 2);
				entity.Property(e => e.NewPrice).HasPrecision(12, 2);
				entity.HasIndex(e => new { e.ProductId, e.Date }).HasDatabaseName("IX_bill_product_price_change_ProductId_Date");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_bill_product_price_change_UserId");
				entity.HasIndex(e => e.PricingUnitId).HasDatabaseName("IX_bill_product_price_change_PricingUnitId");
				entity.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<PricingUnit>().WithMany().HasForeignKey(e => e.PricingUnitId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
