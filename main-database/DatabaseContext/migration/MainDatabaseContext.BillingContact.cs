using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingContactModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingBuyerContact>(entity =>
			{
				entity.ToTable("bill_buyer_contact");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(BuyerContactLimits.Name);
				entity.Property(e => e.Email).HasMaxLength(BuyerContactLimits.Email);
				entity.Property(e => e.Phone).HasMaxLength(BuyerContactLimits.Phone);
				entity.Property(e => e.Address).HasMaxLength(BuyerContactLimits.Address);
				entity.Property(e => e.PurchaseOrderNumber).HasMaxLength(BuyerContactLimits.PurchaseOrderNumber);
				entity.HasIndex(e => e.CompanyId).IsUnique().HasDatabaseName("UX_bill_buyer_contact_company");
				entity.HasIndex(e => e.UpdatedByUserId).HasDatabaseName("IX_bill_buyer_contact_UpdatedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingBuyerContactChange>(entity =>
			{
				entity.ToTable("bill_buyer_contact_change");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(BuyerContactLimits.Name);
				entity.Property(e => e.Email).HasMaxLength(BuyerContactLimits.Email);
				entity.Property(e => e.Phone).HasMaxLength(BuyerContactLimits.Phone);
				entity.Property(e => e.Address).HasMaxLength(BuyerContactLimits.Address);
				entity.Property(e => e.PurchaseOrderNumber).HasMaxLength(BuyerContactLimits.PurchaseOrderNumber);
				entity.HasIndex(e => new { e.CompanyId, e.Id }).HasDatabaseName("IX_bill_buyer_contact_change_company");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_bill_buyer_contact_change_UserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
