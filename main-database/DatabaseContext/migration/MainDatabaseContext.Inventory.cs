using db_model.Companies;
using db_model.Inventory;
using db_model.OrgStructure;
using db_model.BillingManagement;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createInventoryModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<StockLocation>(entity =>
			{
				entity.ToTable("stock_location");
				entity.Property(e => e.Name).HasMaxLength(StockLimits.LocationName);
				entity.HasIndex(e => e.CompanyId);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<StockItem>(entity =>
			{
				entity.ToTable("stock_item", t =>
				{
					t.HasCheckConstraint("CK_stock_item_Source", "(\"ProductId\" IS NOT NULL AND \"Name\" IS NULL AND \"PartNumber\" IS NULL AND \"Description\" IS NULL) OR (\"ProductId\" IS NULL AND \"Name\" IS NOT NULL AND \"PartNumber\" IS NOT NULL)");
					t.HasCheckConstraint("CK_stock_item_Quantity", "((\"TypeId\" = 2) = (\"Quantity\" IS NULL)) AND (\"Quantity\" IS NULL OR \"Quantity\" >= 0)");
					t.HasCheckConstraint("CK_stock_item_Ids", "\"TypeId\" IN (1, 2, 3) AND \"StatusId\" IN (1, 2, 3, 4, 5) AND \"StateId\" IN (1, 2, 3, 4)");
					t.HasCheckConstraint("CK_stock_item_Money", "\"UnitCost\" >= 0 AND (\"BundlePrice\" IS NULL OR \"BundlePrice\" >= 0)");
				});
				entity.Property(e => e.Name).HasMaxLength(StockLimits.Name);
				entity.Property(e => e.PartNumber).HasMaxLength(StockLimits.PartNumber);
				entity.Property(e => e.Description).HasMaxLength(StockLimits.Description);
				entity.Property(e => e.UnitCost).HasPrecision(12, 2);
				entity.Property(e => e.BundlePrice).HasPrecision(12, 2);
				entity.HasIndex(e => new { e.CompanyId, e.ProductId }).IsUnique().HasFilter("\"ProductId\" IS NOT NULL");
				entity.HasIndex(e => new { e.CompanyId, e.PartNumber }).IsUnique().HasFilter("\"PartNumber\" IS NOT NULL");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.VendorCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<StockLocation>().WithMany().HasForeignKey(e => e.LocationId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgUnit>().WithMany().HasForeignKey(e => e.OrgUnitId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<StockMovement>(entity =>
			{
				entity.ToTable("stock_movement", t => t.HasCheckConstraint("CK_stock_movement_Quantities", "\"Change\" <> 0 AND \"After\" = \"Before\" + \"Change\" AND \"After\" >= 0"));
				entity.Property(e => e.Source).HasMaxLength(StockLimits.Source);
				entity.Property(e => e.Reference).HasMaxLength(StockLimits.Reference);
				entity.Property(e => e.Note).HasMaxLength(StockLimits.Note);
				entity.HasIndex(e => new { e.ItemId, e.Id });
				entity.HasIndex(e => new { e.CompanyId, e.Id });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<StockItem>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<StockItemFile>(entity =>
			{
				entity.ToTable("stock_item_file", t => t.HasCheckConstraint("CK_stock_item_file_KindId", "\"KindId\" IN (1, 2)"));
				entity.Property(e => e.FileName).HasMaxLength(64);
				entity.Property(e => e.OriginalName).HasMaxLength(StockLimits.FileName);
				entity.Property(e => e.ContentType).HasMaxLength(100);
				entity.HasIndex(e => new { e.ItemId, e.KindId }).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<StockItem>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<StockAssembly>(entity =>
			{
				entity.ToTable("stock_assembly");
				entity.Property(e => e.Name).HasMaxLength(CheckoutLimits.AssemblyName);
				entity.Property(e => e.Code).HasMaxLength(CheckoutLimits.Code);
				entity.Property(e => e.Note).HasMaxLength(CheckoutLimits.Note);
				entity.HasIndex(e => new { e.CompanyId, e.Code }).IsUnique().HasFilter("\"ArchivedDate\" IS NULL");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<StockLocation>().WithMany().HasForeignKey(e => e.LocationId).OnDelete(DeleteBehavior.Restrict);
				// An archived kit cannot be opened any more, so it must not keep a branch from being deleted.
				entity.HasOne<OrgUnit>().WithMany().HasForeignKey(e => e.OrgUnitId).OnDelete(DeleteBehavior.SetNull);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<StockAssemblyPart>(entity =>
			{
				entity.ToTable("stock_assembly_part", t => t.HasCheckConstraint("CK_stock_assembly_part_Quantity", "\"Quantity\" >= 1"));
				entity.HasKey(e => new { e.AssemblyId, e.ItemId });
				entity.HasOne<StockAssembly>().WithMany().HasForeignKey(e => e.AssemblyId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<StockItem>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<StockCheckout>(entity =>
			{
				entity.ToTable("stock_checkout", t =>
				{
					t.HasCheckConstraint("CK_stock_checkout_Subject", "(\"ItemId\" IS NULL) <> (\"AssemblyId\" IS NULL)");
					t.HasCheckConstraint("CK_stock_checkout_Quantity", "\"Quantity\" >= 1");
					t.HasCheckConstraint("CK_stock_checkout_Dates", "\"DueDate\" >= \"OutDate\" AND (\"ReturnedDate\" IS NULL OR \"ReturnedDate\" >= \"OutDate\")");
					t.HasCheckConstraint("CK_stock_checkout_Return", "num_nulls(\"ReturnedDate\", \"ReturnStateId\", \"ReturnedByUserId\", \"ReturnRecordedDate\") IN (0, 4)");
					t.HasCheckConstraint("CK_stock_checkout_ReturnState", "\"ReturnStateId\" IN (1, 2, 3, 4)");
				});
				entity.Property(e => e.Name).HasMaxLength(CheckoutLimits.AssemblyName);
				entity.Property(e => e.Code).HasMaxLength(CheckoutLimits.Code);
				entity.Property(e => e.PersonName).HasMaxLength(CheckoutLimits.PersonName);
				entity.Property(e => e.AssetJob).HasMaxLength(CheckoutLimits.AssetJob);
				entity.Property(e => e.Note).HasMaxLength(CheckoutLimits.Note);
				entity.HasIndex(e => new { e.CompanyId, e.ReturnedDate, e.DueDate });
				entity.HasIndex(e => e.AssemblyId);
				entity.HasIndex(e => e.PersonUserId);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<StockItem>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<StockAssembly>().WithMany().HasForeignKey(e => e.AssemblyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.PersonUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ReturnedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<StockCheckoutPart>(entity =>
			{
				entity.ToTable("stock_checkout_part", t => t.HasCheckConstraint("CK_stock_checkout_part_Quantity", "\"Quantity\" >= 1"));
				entity.HasKey(e => new { e.CheckoutId, e.ItemId });
				entity.HasIndex(e => e.ItemId);
				entity.HasOne<StockCheckout>().WithMany().HasForeignKey(e => e.CheckoutId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<StockItem>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
