using db_model.CompanyModules;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createCompanyModulesModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<CompanyModuleEvent>(entity =>
			{
				entity.ToTable("company_module_event");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ModuleKey).HasMaxLength(CompanyModuleLimits.Key);
				entity.HasIndex(e => new { e.CompanyId, e.ModuleKey, e.Id });
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.UserManagement.User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CompanyServiceOffer>(entity =>
			{
				entity.ToTable("company_service_offer");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ServiceKey).HasMaxLength(CompanyModuleLimits.Key);
				entity.HasIndex(e => e.ServiceKey).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.BillingManagement.Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CompanyServicePackage>(entity =>
			{
				entity.ToTable("company_service_package");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(CompanyServiceLimits.PackageName);
				entity.Property(e => e.Text).HasMaxLength(CompanyServiceLimits.PackageText);
				entity.HasIndex(e => new { e.OwnerCompanyId, e.Name }).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.BillingManagement.Product>().WithMany().HasForeignKey(e => e.ProductId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CompanyAccountPackage>(entity =>
			{
				entity.ToTable("company_account_package");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.OwnerCompanyId, e.CompanyId }).IsUnique().HasFilter("\"EndedDate\" IS NULL");
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyServicePackage>().WithMany().HasForeignKey(e => e.PackageId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.UserManagement.User>().WithMany().HasForeignKey(e => e.SetByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.UserManagement.User>().WithMany().HasForeignKey(e => e.EndedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CompanyServiceGrant>(entity =>
			{
				entity.ToTable("company_service");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ServiceKey).HasMaxLength(CompanyModuleLimits.Key);
				entity.HasIndex(e => new { e.CompanyId, e.ServiceKey, e.BasisId }).IsUnique().HasFilter("\"EndedDate\" IS NULL AND \"BasisId\" IN (1, 2, 4)").HasDatabaseName("UX_company_service_open");
				entity.HasIndex(e => e.OrderLineId).IsUnique().HasFilter("\"BasisId\" = 3").HasDatabaseName("UX_company_service_order_line");
				entity.HasIndex(e => e.CompanyId);
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyServicePackage>().WithMany().HasForeignKey(e => e.PackageId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.BillingManagement.BillingDocumentLine>().WithMany().HasForeignKey(e => e.OrderLineId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.UserManagement.User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.UserManagement.User>().WithMany().HasForeignKey(e => e.EndedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CompanyServiceChange>(entity =>
			{
				entity.ToTable("company_service_change");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ServiceKey).HasMaxLength(CompanyModuleLimits.Key);
				entity.Property(e => e.OldValue).HasMaxLength(CompanyServiceLimits.LogValue);
				entity.Property(e => e.NewValue).HasMaxLength(CompanyServiceLimits.LogValue);
				entity.HasIndex(e => new { e.CompanyId, e.ServiceKey, e.KindId, e.CreationDate });
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyServicePackage>().WithMany().HasForeignKey(e => e.PackageId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.UserManagement.User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
