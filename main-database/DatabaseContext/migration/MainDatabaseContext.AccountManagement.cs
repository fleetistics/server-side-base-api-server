using Microsoft.EntityFrameworkCore;
using db_model.AccountManagement;
using db_model.Companies;
using db_model.BillingManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createAccountManagementModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<CompanyAccount>(entity =>
			{
				entity.ToTable("account_company_account", t =>
				{
					t.HasCheckConstraint("CK_account_company_account_not_self", "\"OwnerCompanyId\" <> \"CompanyId\"");
					t.HasCheckConstraint("CK_account_company_account_discount", "\"DiscountPercent\" BETWEEN 0 AND 100");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ContactLinkCreated).HasDefaultValue(false);
				entity.Property(e => e.TaxExempt).HasDefaultValue(false);
				entity.Property(e => e.DiscountPercent).HasPrecision(5, 2).HasDefaultValue(0m);
				entity.Property(e => e.PaymentTermId).HasDefaultValue(BillingPaymentTerm.Net30);
				// The rule: one row per (owner, account). The service maps the violation (no pre-check); it starts with OwnerCompanyId, so it also serves the owner FK and the list.
				entity.HasIndex(e => new { e.OwnerCompanyId, e.CompanyId }).IsUnique().HasDatabaseName("UX_account_company_account_owner_company");
				entity.HasIndex(e => e.CompanyId);   // FK index
				// Restrict: no endpoint deletes companies, and an account row has business history.
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingPaymentTerm>().WithMany().HasForeignKey(e => e.PaymentTermId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
