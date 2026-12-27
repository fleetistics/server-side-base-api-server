using db_model.Home;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createHomeModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<HomeStepDismissal>(entity =>
			{
				entity.ToTable("home_step_dismissal");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Kind).HasMaxLength(HomeStepKinds.Length);
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.Kind, e.RecordId }).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<UserHomeLayout>(entity =>
			{
				entity.ToTable("user_home_layout");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.CompanyId, e.UserId }).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
