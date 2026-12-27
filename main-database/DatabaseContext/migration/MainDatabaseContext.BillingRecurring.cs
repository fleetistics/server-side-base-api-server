using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingRecurringModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingRecurringFirstDays>(entity =>
			{
				entity.ToTable("bill_recurring_first_days", t => t.HasCheckConstraint("CK_bill_recurring_first_days_range", "\"ToDate\" >= \"FromDate\" AND \"Amount\" >= 0"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Amount).HasPrecision(18, 2);
				entity.HasIndex(e => e.ChargeId).IsUnique().HasDatabaseName("UX_bill_recurring_first_days_charge");
				entity.HasIndex(e => e.InvoiceId).HasDatabaseName("IX_bill_recurring_first_days_invoice");
				entity.HasOne<BillingRecurringCharge>().WithMany().HasForeignKey(e => e.ChargeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingRecurringPause>(entity =>
			{
				entity.ToTable("bill_recurring_pause", t => t.HasCheckConstraint("CK_bill_recurring_pause_months",
					"EXTRACT(DAY FROM \"FromMonth\") = 1 AND (\"ToMonth\" IS NULL OR (EXTRACT(DAY FROM \"ToMonth\") = 1 AND \"ToMonth\" > \"FromMonth\"))"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.ChargeId).HasDatabaseName("IX_bill_recurring_pause_charge");
				// At most one open pause per charge. Named apart so that it does not replace the index above.
				entity.HasIndex(e => e.ChargeId, "UX_bill_recurring_pause_open").IsUnique().HasFilter("\"ToMonth\" IS NULL");
				entity.HasOne<BillingRecurringCharge>().WithMany().HasForeignKey(e => e.ChargeId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingRemitTo>(entity =>
			{
				entity.ToTable("bill_remit_to");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Payee).HasMaxLength(RemitToLimits.Payee);
				entity.Property(e => e.Address).HasMaxLength(RemitToLimits.Address);
				entity.Property(e => e.Phone).HasMaxLength(RemitToLimits.Phone);
				entity.Property(e => e.Email).HasMaxLength(RemitToLimits.Email);
				entity.Property(e => e.Note).HasMaxLength(RemitToLimits.Note);
				entity.HasIndex(e => e.SellerCompanyId).IsUnique().HasDatabaseName("UX_bill_remit_to_seller");
				entity.HasIndex(e => e.UpdatedByUserId).HasDatabaseName("IX_bill_remit_to_UpdatedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
