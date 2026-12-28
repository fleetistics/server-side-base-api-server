using db_model.FleetManagement;
using db_model.MediaViewer;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createMediaViewerModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<MediaViewerItem>(entity =>
			{
				entity.ToTable("media_viewer_item", t =>
				{
					t.HasCheckConstraint("CK_media_viewer_item_Source", "num_nonnulls(\"WorkOrderPhotoId\", \"IncidentFileId\") = 1");
					t.HasCheckConstraint("CK_media_viewer_item_LockedArchived", "NOT (\"IsLocked\" AND \"IsArchived\")");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.WorkOrderPhotoId).IsUnique();
				entity.HasIndex(e => e.IncidentFileId).IsUnique();
				// Removing a file takes its marks with it.
				entity.HasOne<FleetWorkOrderPhoto>().WithMany().HasForeignKey(e => e.WorkOrderPhotoId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<FleetIncidentFile>().WithMany().HasForeignKey(e => e.IncidentFileId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
