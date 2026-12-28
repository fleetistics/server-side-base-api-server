using db_model.Dashboard;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createDashboardModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<UserDashboardLayout>(entity =>
			{
				entity.ToTable("user_dashboard_layout");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.DashboardKey).HasMaxLength(DashboardLimits.Key);
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.DashboardKey }).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
