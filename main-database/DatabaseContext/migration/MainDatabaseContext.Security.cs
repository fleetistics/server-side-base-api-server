using Microsoft.EntityFrameworkCore;
using db_model.Security;
using exs.modelCommons.UserManagement;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createSecurityModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<UserPasswordHistory>(entity =>
			{
				entity.ToTable("user_password_history");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.PasswordHash).IsRequired();
				entity.HasIndex(e => e.UserId);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
			});
		}
	}
}
