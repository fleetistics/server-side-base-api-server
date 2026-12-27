using db_model.Assets;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.Roadside;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createRoadsideModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<RoadsideEvent>(entity =>
			{
				entity.ToTable("roadside_event", t =>
				{
					t.HasCheckConstraint("CK_roadside_event_Status", $"\"StatusId\" BETWEEN {RoadsideStatus.Active} AND {RoadsideStatus.Cancelled}");
					t.HasCheckConstraint("CK_roadside_event_Type", $"\"TypeId\" BETWEEN 1 AND {RoadsideType.Names.Count}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.DriverPhone).HasMaxLength(RoadsideLimits.Phone);
				entity.Property(e => e.Location).HasMaxLength(RoadsideLimits.Location);
				entity.Property(e => e.Point).HasColumnType("geometry (Point, 4326)");
				entity.Property(e => e.MileMarker).HasMaxLength(RoadsideLimits.MileMarker);
				entity.Property(e => e.CustomerJob).HasMaxLength(RoadsideLimits.CustomerJob);
				entity.Property(e => e.Notes).HasMaxLength(RoadsideLimits.Notes);
				entity.Property(e => e.Provider).HasMaxLength(RoadsideLimits.Provider);
				entity.Property(e => e.Cost).HasColumnType("numeric(12,2)");
				entity.Property(e => e.Outcome).HasMaxLength(RoadsideLimits.Outcome);
				entity.Property(e => e.CancelReason).HasMaxLength(RoadsideLimits.Reason);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				// One open event per asset.
				entity.HasIndex(e => e.CompanyAssetId, "IX_roadside_event_OpenAsset").IsUnique()
					.HasFilter($"\"StatusId\" IN ({RoadsideStatus.Active}, {RoadsideStatus.Acknowledged}, {RoadsideStatus.Dispatched})");
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasIndex(e => new { e.CompanyId, e.CreationDate });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<FleetWorkOrder>().WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DriverUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.AcknowledgedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DispatchedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ResolvedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CancelledByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RoadsideEventFile>(entity =>
			{
				entity.ToTable("roadside_event_file", t => t.HasCheckConstraint("CK_roadside_event_file_kind", $"\"KindId\" BETWEEN 1 AND {IncidentFileKind.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(IncidentLimits.FileName);
				entity.Property(e => e.OriginalName).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.ContentType).HasMaxLength(IncidentLimits.ContentType);
				entity.HasIndex(e => e.FileName).IsUnique();
				entity.HasOne<RoadsideEvent>().WithMany().HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
