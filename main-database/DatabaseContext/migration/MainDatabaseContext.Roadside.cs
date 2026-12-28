using db_model.Assets;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.Roadside;
using db_model.ScheduledReports;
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
			createRoadsideSettingsModel(modelBuilder);
		}

		private void createRoadsideSettingsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<RoadsideSettings>(entity =>
			{
				entity.ToTable("roadside_settings", t => t.HasCheckConstraint("CK_roadside_settings_minutes", $"\"RemindMinutes\" BETWEEN 1 AND {RoadsideSettingsDefaults.MaxRemindMinutes}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.PortalUrl).HasMaxLength(ScheduledReportLimits.Url);
				entity.HasIndex(e => e.CompanyId).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RoadsideSettingsPerson>(entity =>
			{
				entity.ToTable("roadside_settings_person", t => t.HasCheckConstraint("CK_roadside_settings_person_kind", $"\"KindId\" BETWEEN {RoadsideNoticeKind.Created} AND {RoadsideNoticeKind.Reminder}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.KindId }).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RoadsideProvider>(entity =>
			{
				entity.ToTable("roadside_provider", t => t.HasCheckConstraint("CK_roadside_provider_default", "NOT \"IsDefault\" OR \"IsActive\""));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(RoadsideLimits.Provider).UseCollation(CaseInsensitiveCollation);
				entity.Property(e => e.Phone).HasMaxLength(RoadsideLimits.Phone);
				entity.HasIndex(e => new { e.CompanyId, e.Name }).IsUnique();
				entity.HasIndex(e => e.CompanyId, "IX_roadside_provider_Default").IsUnique().HasFilter("\"IsDefault\"");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RoadsideNotice>(entity =>
			{
				entity.ToTable("roadside_notice", t =>
				{
					t.HasCheckConstraint("CK_roadside_notice_kind", $"\"KindId\" BETWEEN {RoadsideNoticeKind.Created} AND {RoadsideNoticeKind.Reminder}");
					t.HasCheckConstraint("CK_roadside_notice_status", $"\"StatusId\" BETWEEN {RoadsideNoticeStatus.Waiting} AND {RoadsideNoticeStatus.Canceled}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.EventId, e.KindId }).IsUnique();
				// The worker looks only for waiting notices.
				entity.HasIndex(e => e.DueDate).HasFilter($"\"StatusId\" = {RoadsideNoticeStatus.Waiting}");
				entity.HasOne<RoadsideEvent>().WithMany().HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RoadsideNoticeEmail>(entity =>
			{
				entity.ToTable("roadside_notice_email", t => t.HasCheckConstraint("CK_roadside_notice_email_status", $"\"EmailStatusId\" BETWEEN 1 AND {ReportEmailStatus.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.EmailRef).HasMaxLength(ScheduledReportLimits.EmailRef);
				entity.Property(e => e.Problem).HasMaxLength(ScheduledReportLimits.Problem);
				entity.HasIndex(e => new { e.NoticeId, e.UserId }).IsUnique();
				entity.HasIndex(e => new { e.EmailStatusId, e.Id }).HasFilter($"\"EmailStatusId\" IN ({ReportEmailStatus.Waiting}, {ReportEmailStatus.Sending}, {ReportEmailStatus.Accepted})");
				entity.HasOne<RoadsideNotice>().WithMany().HasForeignKey(e => e.NoticeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
