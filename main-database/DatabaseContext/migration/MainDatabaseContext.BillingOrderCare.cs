using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingOrderCareModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingOrderSite>(entity =>
			{
				entity.ToTable("bill_order_site");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Street).HasMaxLength(OrderCareLimits.Street);
				entity.Property(e => e.City).HasMaxLength(OrderCareLimits.City);
				entity.Property(e => e.State).HasMaxLength(OrderCareLimits.State);
				entity.Property(e => e.Zip).HasMaxLength(OrderCareLimits.Zip);
				entity.Property(e => e.ContactName).HasMaxLength(OrderCareLimits.ContactName);
				entity.Property(e => e.ContactPhone).HasMaxLength(OrderCareLimits.ContactPhone);
				entity.Property(e => e.AccessNotes).HasMaxLength(OrderCareLimits.AccessNotes);
				entity.HasIndex(e => e.OrderId).IsUnique().HasDatabaseName("UX_bill_order_site_OrderId");
				entity.HasIndex(e => e.UpdatedByUserId).HasDatabaseName("IX_bill_order_site_UpdatedByUserId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingDeliveryLocation>(entity =>
			{
				entity.ToTable("bill_delivery_location");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Street).HasMaxLength(OrderCareLimits.Street);
				entity.Property(e => e.City).HasMaxLength(OrderCareLimits.City);
				entity.Property(e => e.State).HasMaxLength(OrderCareLimits.State);
				entity.Property(e => e.Zip).HasMaxLength(OrderCareLimits.Zip);
				entity.Property(e => e.ContactName).HasMaxLength(OrderCareLimits.ContactName);
				entity.Property(e => e.ContactPhone).HasMaxLength(OrderCareLimits.ContactPhone);
				entity.Property(e => e.AccessNotes).HasMaxLength(OrderCareLimits.AccessNotes);
				entity.HasIndex(e => new { e.UserId, e.BuyerCompanyId }).HasDatabaseName("IX_bill_delivery_location_user");
				entity.HasIndex(e => e.BuyerCompanyId).HasDatabaseName("IX_bill_delivery_location_BuyerCompanyId");
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.BuyerCompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingQuoteRequest>(entity =>
			{
				entity.ToTable("bill_quote_request");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Need).HasMaxLength(OrderCareLimits.Need);
				entity.Property(e => e.CloseNote).HasMaxLength(OrderCareLimits.CloseNote);
				entity.HasIndex(e => new { e.SellerCompanyId, e.ClosedAt }).HasDatabaseName("IX_bill_quote_request_seller");
				entity.HasIndex(e => new { e.BuyerCompanyId, e.SellerCompanyId }).HasDatabaseName("IX_bill_quote_request_buyer");
				entity.HasIndex(e => e.QuoteId).IsUnique().HasDatabaseName("UX_bill_quote_request_QuoteId");
				entity.HasIndex(e => e.SourceOrderId).HasDatabaseName("IX_bill_quote_request_SourceOrderId");
				entity.HasIndex(e => e.RequestedByUserId).HasDatabaseName("IX_bill_quote_request_RequestedByUserId");
				entity.HasIndex(e => e.ClosedByUserId).HasDatabaseName("IX_bill_quote_request_ClosedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.BuyerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ClosedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.SourceOrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.QuoteId).OnDelete(DeleteBehavior.SetNull);
			});

			modelBuilder.Entity<BillingQuoteRequestItem>(entity =>
			{
				entity.ToTable("bill_quote_request_item");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Sku).HasMaxLength(OrderCareLimits.ProductSku);
				entity.Property(e => e.Name).HasMaxLength(OrderCareLimits.ProductName);
				entity.Property(e => e.Quantity).HasPrecision(12, 2);
				entity.HasIndex(e => e.RequestId).HasDatabaseName("IX_bill_quote_request_item_RequestId");
				entity.HasOne<BillingQuoteRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<BillingShipment>(entity =>
			{
				entity.ToTable("bill_shipment");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.CancelReason).HasMaxLength(OrderCareLimits.CancelReason);
				entity.HasIndex(e => new { e.OrderId, e.Number }).IsUnique().HasDatabaseName("UX_bill_shipment_number");
				entity.HasIndex(e => e.SellerCompanyId).HasDatabaseName("IX_bill_shipment_SellerCompanyId");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_bill_shipment_CreatedByUserId");
				entity.HasIndex(e => e.CancelledByUserId).HasDatabaseName("IX_bill_shipment_CancelledByUserId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CancelledByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingShipmentItem>(entity =>
			{
				entity.ToTable("bill_shipment_item");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Supplier).HasMaxLength(OrderCareLimits.Supplier);
				entity.Property(e => e.SupplierPo).HasMaxLength(OrderCareLimits.SupplierPo);
				entity.Property(e => e.SerialNumbers).HasMaxLength(OrderCareLimits.Serials);
				entity.Property(e => e.Imeis).HasMaxLength(OrderCareLimits.Serials);
				entity.Property(e => e.Carrier).HasMaxLength(SalesQuoteLimits.Carrier);
				entity.Property(e => e.TrackingNumber).HasMaxLength(SalesQuoteLimits.TrackingNumber);
				entity.Property(e => e.Quantity).HasPrecision(12, 2);
				entity.HasIndex(e => new { e.ShipmentId, e.LineId }).IsUnique().HasDatabaseName("UX_bill_shipment_item_line");
				entity.HasIndex(e => e.LineId).HasDatabaseName("IX_bill_shipment_item_LineId");
				entity.HasOne<BillingShipment>().WithMany().HasForeignKey(e => e.ShipmentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocumentLine>().WithMany().HasForeignKey(e => e.LineId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingShipmentPhoto>(entity =>
			{
				entity.ToTable("bill_shipment_photo");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(OrderCareLimits.FileName);
				entity.Property(e => e.ContentType).HasMaxLength(OrderCareLimits.ContentType);
				entity.HasIndex(e => e.ShipmentId).HasDatabaseName("IX_bill_shipment_photo_ShipmentId");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_bill_shipment_photo_CreatedByUserId");
				entity.HasOne<BillingShipment>().WithMany().HasForeignKey(e => e.ShipmentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
