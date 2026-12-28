using db_model.Companies;
using db_model.FieldApp;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createFieldAppModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<FieldAlertAcknowledgement>(entity =>
			{
				entity.ToTable("field_alert_acknowledgement");
				entity.HasKey(e => e.UserEmergencyAlertId);
				entity.Property(e => e.UserEmergencyAlertId).ValueGeneratedNever();
				entity.HasOne<UserEmergencyAlert>().WithOne().HasForeignKey<FieldAlertAcknowledgement>(e => e.UserEmergencyAlertId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FieldAppSettingsVersion>(entity =>
			{
				entity.ToTable("field_app_settings_version");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Settings).HasColumnType("jsonb");
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<FieldAppSettingsOverride>(entity =>
			{
				entity.ToTable("field_app_settings_override");
				entity.HasKey(e => new { e.VersionId, e.UserId, e.ModuleId });
				entity.Property(e => e.ModuleId).HasMaxLength(32);
				entity.HasOne<FieldAppSettingsVersion>().WithMany().HasForeignKey(e => e.VersionId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
