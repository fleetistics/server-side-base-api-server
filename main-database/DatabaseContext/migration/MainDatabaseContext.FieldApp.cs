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
		}
	}
}
