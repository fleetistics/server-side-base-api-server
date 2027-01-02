using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingTaxModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingTaxSettings>(entity =>
			{
				entity.ToTable("bill_tax_settings");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.CompanyId).IsUnique().HasDatabaseName("UX_bill_tax_settings_company");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingTaxState>(entity =>
			{
				entity.ToTable("bill_tax_state", t => t.HasCheckConstraint("CK_bill_tax_state_rate", "\"Rate\" IS NULL OR (\"Rate\" >= 0 AND \"Rate\" <= 25)"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Code).HasMaxLength(2);
				entity.Property(e => e.Rate).HasPrecision(6, 3);
				entity.HasIndex(e => new { e.CompanyId, e.Code }).IsUnique().HasDatabaseName("UX_bill_tax_state_company_code");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingTaxLocalRate>(entity =>
			{
				entity.ToTable("bill_tax_local_rate", t => t.HasCheckConstraint("CK_bill_tax_local_rate_rate", "\"Rate\" >= 0 AND \"Rate\" <= 25"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.State).HasMaxLength(2);
				entity.Property(e => e.Place).HasMaxLength(BillingTaxLimits.Place);
				entity.Property(e => e.PlaceKey).HasMaxLength(BillingTaxLimits.Place);
				entity.Property(e => e.Rate).HasPrecision(6, 3);
				entity.HasIndex(e => new { e.CompanyId, e.State, e.PlaceKey }).IsUnique().HasDatabaseName("UX_bill_tax_local_rate_place");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingTaxAcknowledgment>(entity =>
			{
				entity.ToTable("bill_tax_acknowledgment");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Ip).HasMaxLength(BillingTaxLimits.Ip);
				entity.Property(e => e.TextVersion).HasMaxLength(BillingTaxLimits.TextVersion);
				entity.Property(e => e.Statement).HasMaxLength(BillingTaxLimits.Statement);
				entity.HasIndex(e => e.CompanyId).HasDatabaseName("IX_bill_tax_acknowledgment_company");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_bill_tax_acknowledgment_UserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingInvoiceTax>(entity =>
			{
				entity.ToTable("bill_invoice_tax");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.State).HasMaxLength(2);
				entity.Property(e => e.ChosenState).HasMaxLength(2);
				entity.Property(e => e.Place).HasMaxLength(BillingTaxLimits.Place);
				entity.Property(e => e.ChosenPlace).HasMaxLength(BillingTaxLimits.Place);
				entity.Property(e => e.StateRate).HasPrecision(6, 3);
				entity.Property(e => e.LocalRate).HasPrecision(6, 3);
				entity.Property(e => e.StateAmount).HasPrecision(18, 2);
				entity.Property(e => e.LocalAmount).HasPrecision(18, 2);
				entity.Property(e => e.ExcessAmount).HasPrecision(18, 2);
				entity.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("UX_bill_invoice_tax_document");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Cascade);
			});
		}
	}
}
