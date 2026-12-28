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
		}
	}
}
