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

			modelBuilder.Entity<StockCheckoutReminder>(entity =>
			{
				entity.ToTable("stock_checkout_reminder", t => t.HasCheckConstraint("CK_stock_checkout_reminder_Days", "\"DaysBefore\" IN (1, 2, 3, 7)"));
				entity.Property(e => e.PortalUrl).HasMaxLength(db_model.Notifications.NotificationLimits.Url);
				entity.HasIndex(e => e.CheckoutId).IsUnique();
				entity.HasOne<StockCheckout>().WithMany().HasForeignKey(e => e.CheckoutId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<StockCheckoutNotice>(entity =>
			{
				entity.ToTable("stock_checkout_notice");
				entity.HasKey(e => new { e.NoticeId, e.CheckoutId });
				entity.HasIndex(e => e.CheckoutId);
				entity.HasOne<db_model.Notifications.CompanyNotice>().WithMany().HasForeignKey(e => e.NoticeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<StockCheckout>().WithMany().HasForeignKey(e => e.CheckoutId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<VendorOrder>(entity =>
			{
				entity.ToTable("stock_vendor_order", t =>
				{
					t.HasCheckConstraint("CK_stock_vendor_order_Ids", "\"StatusId\" IN (1, 2, 3, 4, 5) AND (\"ShippingMethodId\" IS NULL OR \"ShippingMethodId\" IN (1, 2, 3, 4, 5)) AND (\"PaymentTermId\" IS NULL OR \"PaymentTermId\" IN (1, 2, 3, 4, 5))");
					t.HasCheckConstraint("CK_stock_vendor_order_Money", "\"Subtotal\" >= 0 AND \"ShippingCost\" >= 0 AND \"TaxAmount\" >= 0 AND \"Total\" = \"Subtotal\" + \"ShippingCost\" + \"TaxAmount\"");
					t.HasCheckConstraint("CK_stock_vendor_order_Dates", "\"DeliveryDate\" IS NULL OR \"DeliveryDate\" >= \"OrderDate\"");
					t.HasCheckConstraint("CK_stock_vendor_order_ClosedShort", "NOT \"ClosedShort\" OR \"StatusId\" IN (3, 4)");
				});
				entity.Property(e => e.Number).HasMaxLength(VendorOrderLimits.Number);
				entity.Property(e => e.VendorName).HasMaxLength(VendorOrderLimits.VendorName);
				entity.Property(e => e.RequestedByName).HasMaxLength(VendorOrderLimits.PersonName);
				entity.Property(e => e.ShipTo).HasMaxLength(VendorOrderLimits.ShipTo);
				entity.Property(e => e.Note).HasMaxLength(VendorOrderLimits.Note);
				entity.Property(e => e.Subtotal).HasPrecision(18, 2);
				entity.Property(e => e.ShippingCost).HasPrecision(18, 2);
				entity.Property(e => e.TaxAmount).HasPrecision(18, 2);
				entity.Property(e => e.Total).HasPrecision(18, 2);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.StatusId, e.OrderDate });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.VendorCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				// A finished order cannot be edited, so it must not keep a branch from being deleted.
				entity.HasOne<OrgUnit>().WithMany().HasForeignKey(e => e.OrgUnitId).OnDelete(DeleteBehavior.SetNull);
			});

			modelBuilder.Entity<VendorOrderLine>(entity =>
			{
				entity.ToTable("stock_vendor_order_line", t =>
				{
					t.HasCheckConstraint("CK_stock_vendor_order_line_Quantities", "\"Quantity\" >= 1 AND \"Broken\" >= 0 AND \"Broken\" <= \"Received\" AND \"Received\" <= \"Quantity\"");
				});
				entity.Property(e => e.Name).HasMaxLength(StockLimits.Name);
				entity.Property(e => e.PartNumber).HasMaxLength(StockLimits.PartNumber);
				entity.Property(e => e.UnitCost).HasPrecision(18, 2);
				entity.Property(e => e.BundlePrice).HasPrecision(18, 2);
				entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
				entity.Property(e => e.Amount).HasPrecision(18, 2);
				entity.HasIndex(e => new { e.OrderId, e.ItemId }).IsUnique();
				entity.HasIndex(e => e.ItemId);
				entity.HasOne<VendorOrder>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<StockItem>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<VendorOrderReceipt>(entity =>
			{
				entity.ToTable("stock_vendor_order_receipt");
				entity.Property(e => e.Note).HasMaxLength(VendorOrderLimits.StepNote);
				entity.HasOne<VendorOrder>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<VendorOrderReceiptLine>(entity =>
			{
				entity.ToTable("stock_vendor_order_receipt_line", t =>
				{
					t.HasCheckConstraint("CK_stock_vendor_order_receipt_line_Quantities", "\"Received\" >= 1 AND \"Broken\" >= 0 AND \"Broken\" <= \"Received\"");
				});
				entity.HasKey(e => new { e.ReceiptId, e.LineId });
				entity.HasOne<VendorOrderReceipt>().WithMany().HasForeignKey(e => e.ReceiptId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<VendorOrderLine>().WithMany().HasForeignKey(e => e.LineId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<VendorOrderEvent>(entity =>
			{
				entity.ToTable("stock_vendor_order_event", t =>
				{
					t.HasCheckConstraint("CK_stock_vendor_order_event_TypeId", "\"TypeId\" IN (1, 2, 3, 4, 5, 6, 7)");
				});
				entity.Property(e => e.Note).HasMaxLength(VendorOrderLimits.StepNote);
				entity.HasOne<VendorOrder>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<VendorOrderReceipt>().WithMany().HasForeignKey(e => e.ReceiptId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
