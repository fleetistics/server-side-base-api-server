using Microsoft.EntityFrameworkCore;
using db_model.Companies;
using db_model.BillingManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingManagementModel(ModelBuilder modelBuilder)
		{
			createBillingDocumentsModel(modelBuilder);
			createBillingOrdersModel(modelBuilder);
			createBillingInvoicesModel(modelBuilder);
			createBillingCatalogModel(modelBuilder);
			createBillingTermsModel(modelBuilder);
			createBillingDiscountsModel(modelBuilder);
			createBillingSalesModel(modelBuilder);
			createBillingOrderCareModel(modelBuilder);
			createBillingReturnsModel(modelBuilder);
			createBillingRecurringModel(modelBuilder);
			createBillingTaxModel(modelBuilder);
			createBillingContactModel(modelBuilder);
			createBillingSignatureModel(modelBuilder);
			modelBuilder.Entity<ProductCategory>(entity =>
			{
				entity.ToTable("bill_product_category");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new ProductCategory { Id = ProductCategory.Subscription, Name = "Subscription", IsRecurring = true, IsPhysical = false },
					new ProductCategory { Id = ProductCategory.Hardware, Name = "Hardware", IsRecurring = false, IsPhysical = true },
					new ProductCategory { Id = ProductCategory.Service, Name = "Service", IsRecurring = false, IsPhysical = false },
					new ProductCategory { Id = ProductCategory.Support, Name = "Support", IsRecurring = true, IsPhysical = false },
					new ProductCategory { Id = ProductCategory.Fee, Name = "Fee", IsRecurring = false, IsPhysical = false });
			});

			modelBuilder.Entity<PricingUnit>(entity =>
			{
				entity.ToTable("bill_pricing_unit");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new PricingUnit { Id = PricingUnit.Users, Name = "Users" },
					new PricingUnit { Id = PricingUnit.Assets, Name = "Assets" },
					new PricingUnit { Id = PricingUnit.Items, Name = "Items" },
					new PricingUnit { Id = PricingUnit.Other, Name = "Other" });
			});

			modelBuilder.Entity<ProductServiceLevel>(entity =>
			{
				entity.ToTable("bill_service_level");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new ProductServiceLevel { Id = ProductServiceLevel.Account, Name = "Account" },
					new ProductServiceLevel { Id = ProductServiceLevel.PerUser, Name = "Per user" });
			});

			modelBuilder.Entity<Product>(entity =>
			{
				entity.ToTable("bill_product", t =>
				{
					// Backstops for anything that writes around the service; the service's rules are the real check.
					t.HasCheckConstraint("CK_bill_product_sku", "\"Sku\" COLLATE \"C\" ~ '^[A-Za-z0-9._-]+$'");
					t.HasCheckConstraint("CK_bill_product_name_not_blank", "char_length(btrim(\"Name\")) > 0");
					// Formatted with the invariant culture: on a machine with a comma decimal separator "{x:0.00}" wrote 1000000,00, invalid SQL (fix of 14 Dec 2026, approved).
					t.HasCheckConstraint("CK_bill_product_price_range", FormattableString.Invariant($"\"Price\" >= 0 AND \"Price\" <= {ProductLimits.MaxPrice:0.00}"));
					t.HasCheckConstraint("CK_bill_product_licenses", $"\"MaxLicenses\" BETWEEN 1 AND {ProductLimits.MaxLicenses} AND (\"ServiceLevelId\" <> {ProductServiceLevel.Account} OR \"MaxLicenses\" = 1)");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Sku).HasMaxLength(ProductLimits.Sku);
				entity.Property(e => e.Name).HasMaxLength(ProductLimits.Name);
				entity.Property(e => e.Description).HasMaxLength(ProductLimits.Description);
				entity.Property(e => e.Unit).HasMaxLength(ProductLimits.Unit);
				entity.Property(e => e.VendorContact).HasMaxLength(ProductLimits.VendorContact);
				entity.Property(e => e.VendorPhone).HasMaxLength(ProductLimits.VendorPhone);
				entity.Property(e => e.Price).HasPrecision(12, 2);
				// The SKU compares case-insensitively in the database (shared collation), so the service uses a plain == and never Contains on it.
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.Sku).UseCollation(CaseInsensitiveCollation);
				}
				// The rule: no pre-check query, the service maps the violation. It starts with SellerCompanyId, so it also serves the FK and the list (ORDER BY Sku).
				entity.HasIndex(e => new { e.SellerCompanyId, e.Sku }).IsUnique().HasDatabaseName("UX_bill_product_sku");
				entity.HasIndex(e => e.VendorCompanyId).HasDatabaseName("IX_bill_product_VendorCompanyId");   // FK index
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				// Restrict, not SetNull: the vendor link stays visible if the company is ever touched; companies are soft-deleted anyway.
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.VendorCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<ProductCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<ProductServiceLevel>().WithMany().HasForeignKey(e => e.ServiceLevelId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<PriceTier>(entity =>
			{
				entity.ToTable("bill_price_tier", t =>
				{
					t.HasCheckConstraint("CK_bill_price_tier_qty", $"\"FromQty\" BETWEEN 0 AND {ProductLimits.MaxQty} AND (\"ToQty\" IS NULL OR (\"ToQty\" >= \"FromQty\" AND \"ToQty\" <= {ProductLimits.MaxQty}))");
					// Formatted with the invariant culture: on a machine with a comma decimal separator "{x:0.00}" wrote 1000000,00, invalid SQL (fix of 14 Dec 2026, approved).
					t.HasCheckConstraint("CK_bill_price_tier_price", FormattableString.Invariant($"\"WholesalePrice\" BETWEEN 0 AND {ProductLimits.MaxPrice:0.00} AND \"RetailPrice\" BETWEEN 0 AND {ProductLimits.MaxPrice:0.00}"));
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.WholesalePrice).HasPrecision(12, 2);
				entity.Property(e => e.RetailPrice).HasPrecision(12, 2);
				// FK index and the tier query of the list. No unique index: overlap is a rule on the whole replaced set.
				entity.HasIndex(e => e.ProductId).HasDatabaseName("IX_bill_price_tier_ProductId");
				// Cascade: the tiers are owned by the product and mean nothing without it (products are never deleted).
				entity.HasOne<Product>().WithMany(p => p.Tiers).HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<PricingUnit>().WithMany().HasForeignKey(e => e.PricingUnitId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
