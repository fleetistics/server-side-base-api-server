using db_model.Assets;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.Gps;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createFleetManagementModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<FleetGroup>(entity =>
			{
				var colors = string.Join(", ", FleetGroupColors.All.Select(c => $"'{c}'"));
				entity.ToTable("fleet_group", t => t.HasCheckConstraint("CK_fleet_group_color", $"\"Color\" IN ({colors})"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(FleetGroupLimits.Name);
				entity.Property(e => e.Description).HasMaxLength(FleetGroupLimits.Description);
				entity.Property(e => e.Color).HasMaxLength(FleetGroupLimits.Color);
				entity.HasIndex(e => e.CompanyId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetGroup2CompanyAsset>(entity =>
			{
				entity.ToTable("fleet_group2company_asset");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// Stricter than the usual unique pair index on a link table: an asset is in at most one group, also for simultaneous moves.
				// The assign upsert names this column in ON CONFLICT.
				entity.HasIndex(e => e.CompanyAssetId).IsUnique().HasDatabaseName("UX_fleet_group2company_asset_asset");
				entity.HasIndex(e => e.FleetGroupId);
				entity.HasOne<FleetGroup>().WithMany().HasForeignKey(e => e.FleetGroupId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
			});
			modelBuilder.Entity<FleetGeofence>(entity =>
			{
				entity.ToTable("fleet_geofence", t =>
				{
					t.HasCheckConstraint("CK_fleet_geofence_type", "\"TypeId\" BETWEEN 1 AND 5");
					t.HasCheckConstraint("CK_fleet_geofence_alert_on", "\"AlertOnId\" BETWEEN 1 AND 4");
					t.HasCheckConstraint("CK_fleet_geofence_applies_to", "\"AppliesToId\" BETWEEN 1 AND 3");
					t.HasCheckConstraint("CK_fleet_geofence_shape",
						"(\"ShapeId\" = 1 AND \"Center\" IS NOT NULL AND \"RadiusMeters\" IS NOT NULL AND \"Area\" IS NULL) OR " +
						"(\"ShapeId\" = 2 AND \"Area\" IS NOT NULL AND \"Center\" IS NULL AND \"RadiusMeters\" IS NULL)");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(FleetGeofenceLimits.Name);
				entity.Property(e => e.Center).HasColumnType("geometry (Point, 4326)");
				entity.Property(e => e.Area).HasColumnType("geometry (Polygon, 4326)");
				entity.HasIndex(e => e.CompanyId);
				entity.HasIndex(e => e.FleetGroupId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				// Deleting a group must keep working: the zone then applies to no asset.
				entity.HasOne<FleetGroup>().WithMany().HasForeignKey(e => e.FleetGroupId).OnDelete(DeleteBehavior.SetNull);
			});

			modelBuilder.Entity<FleetGeofence2CompanyAsset>(entity =>
			{
				entity.ToTable("fleet_geofence2company_asset");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.GeofenceId, e.CompanyAssetId }).IsUnique();
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasOne<FleetGeofence>().WithMany().HasForeignKey(e => e.GeofenceId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<FleetGeofenceState>(entity =>
			{
				entity.ToTable("fleet_geofence_state");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// The detector's ON CONFLICT names these columns.
				entity.HasIndex(e => new { e.GeofenceId, e.CompanyAssetId }).IsUnique();
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasIndex(e => e.GpsDeviceId);
				entity.HasOne<FleetGeofence>().WithMany().HasForeignKey(e => e.GeofenceId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<GpsDevice>().WithMany().HasForeignKey(e => e.GpsDeviceId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<FleetGeofenceAssetPosition>(entity =>
			{
				entity.ToTable("fleet_geofence_asset_position");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.CompanyAssetId).IsUnique();
				entity.HasIndex(e => e.GpsDeviceId);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<GpsDevice>().WithMany().HasForeignKey(e => e.GpsDeviceId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<FleetGeofenceEvent>(entity =>
			{
				entity.ToTable("fleet_geofence_event", t => t.HasCheckConstraint("CK_fleet_geofence_event_direction", "\"DirectionId\" IN (1, 2)"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.GeofenceName).HasMaxLength(FleetGeofenceLimits.Name);
				// Each crossing once, however many servers run.
				entity.HasIndex(e => new { e.GeofenceId, e.CompanyAssetId, e.EventDate }).IsUnique().HasDatabaseName("UX_fleet_geofence_event_crossing");
				entity.HasIndex(e => new { e.CompanyId, e.EventDate });
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasIndex(e => e.DriverUserId);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<FleetGeofence>().WithMany().HasForeignKey(e => e.GeofenceId).OnDelete(DeleteBehavior.SetNull);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DriverUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
