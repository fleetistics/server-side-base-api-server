using db_model.Assets;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.Rideshare;
using db_model.ScheduledReports;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		// The exclusion constraint against double booking is raw SQL in the migration AddRideshare; the model does not know it.
		private void createRideshareModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<RideshareKeyBox>(entity =>
			{
				entity.ToTable("rideshare_key_box");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Serial).HasMaxLength(RideshareKeyLimits.Serial);
				entity.Property(e => e.SerialKey).HasMaxLength(RideshareKeyLimits.Serial);
				entity.Property(e => e.Code).HasMaxLength(RideshareKeyLimits.Code);
				entity.HasIndex(e => new { e.CompanyId, e.SerialKey }).IsUnique().HasFilter("\"RemovedDate\" IS NULL");
				// At most one box per asset.
				entity.HasIndex(e => e.CompanyAssetId).IsUnique().HasFilter("\"CompanyAssetId\" IS NOT NULL");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareKeyBoxMove>(entity =>
			{
				entity.ToTable("rideshare_key_box_move");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.CompanyId, e.KeyBoxId });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<RideshareKeyBox>().WithMany().HasForeignKey(e => e.KeyBoxId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.FromAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.ToAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareBreakdownHelp>(entity =>
			{
				entity.ToTable("rideshare_breakdown_help");
				entity.HasKey(e => new { e.CompanyId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.Property(e => e.WhatToDo).HasMaxLength(RideshareKeyLimits.WhatToDo);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SavedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareBreakdownContact>(entity =>
			{
				entity.ToTable("rideshare_breakdown_contact", t => t.HasCheckConstraint("CK_rideshare_breakdown_contact_Position", $"\"Position\" BETWEEN 1 AND {RideshareKeyLimits.Contacts}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(RideshareKeyLimits.ContactName);
				entity.Property(e => e.WhenToCall).HasMaxLength(RideshareKeyLimits.ContactWhen);
				entity.Property(e => e.Phone).HasMaxLength(RideshareKeyLimits.Phone);
				entity.HasIndex(e => new { e.CompanyId, e.Position }).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareAsset>(entity =>
			{
				entity.ToTable("rideshare_asset", t => t.HasCheckConstraint("CK_rideshare_asset_Mode", $"\"ModeId\" BETWEEN {RideshareMode.Exclude} AND {RideshareMode.OutOfService}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ParkingSpace).HasMaxLength(RideshareLimits.Parking);
				entity.HasIndex(e => e.CompanyAssetId).IsUnique();
				entity.HasIndex(e => e.CompanyId);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareReservation>(entity =>
			{
				entity.ToTable("rideshare_reservation", t =>
				{
					t.HasCheckConstraint("CK_rideshare_reservation_Status", $"\"StatusId\" BETWEEN {RideshareStatus.Reserved} AND {RideshareStatus.Canceled}");
					t.HasCheckConstraint("CK_rideshare_reservation_Times", "\"EndDate\" > \"StartDate\" AND \"BusyFrom\" <= \"StartDate\"");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Purpose).HasMaxLength(RideshareLimits.Purpose);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.StatusId });
				entity.HasIndex(e => new { e.CompanyId, e.StartDate });
				entity.HasIndex(e => e.CompanyAssetId);
				// An asset is out only once.
				entity.HasIndex(e => e.CompanyAssetId, "IX_rideshare_reservation_Out").IsUnique().HasFilter($"\"StatusId\" = {RideshareStatus.CheckedOut}");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DriverUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CanceledByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareInspection>(entity =>
			{
				entity.ToTable("rideshare_inspection", t =>
				{
					t.HasCheckConstraint("CK_rideshare_inspection_Kind", $"\"KindId\" BETWEEN {RideshareStage.Out} AND {RideshareStage.In}");
					t.HasCheckConstraint("CK_rideshare_inspection_Fuel", $"\"Fuel\" BETWEEN 0 AND {RideshareLimits.FullFuel}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Notes).HasMaxLength(RideshareLimits.Notes);
				entity.HasIndex(e => new { e.ReservationId, e.KindId }).IsUnique();
				entity.HasOne<RideshareReservation>().WithMany().HasForeignKey(e => e.ReservationId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareFile>(entity =>
			{
				entity.ToTable("rideshare_file", t =>
				{
					t.HasCheckConstraint("CK_rideshare_file_Stage", $"\"StageId\" BETWEEN {RideshareStage.Out} AND {RideshareStage.In}");
					t.HasCheckConstraint("CK_rideshare_file_kind", $"\"KindId\" BETWEEN 1 AND {IncidentFileKind.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(IncidentLimits.FileName);
				entity.Property(e => e.OriginalName).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.ContentType).HasMaxLength(IncidentLimits.ContentType);
				entity.HasIndex(e => e.FileName).IsUnique();
				entity.HasIndex(e => e.ReservationId);
				entity.HasOne<RideshareReservation>().WithMany().HasForeignKey(e => e.ReservationId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareIssue>(entity =>
			{
				entity.ToTable("rideshare_issue", t => t.HasCheckConstraint("CK_rideshare_issue_Kind", $"\"KindId\" BETWEEN {RideshareIssueKind.Damage} AND {RideshareIssueKind.Other}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Text).HasMaxLength(RideshareLimits.Issue);
				entity.HasIndex(e => e.ReservationId);
				entity.HasOne<RideshareReservation>().WithMany().HasForeignKey(e => e.ReservationId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareSettings>(entity =>
			{
				entity.ToTable("rideshare_settings");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.KeyPickupText).HasMaxLength(RideshareLimits.KeyText);
				entity.Property(e => e.KeyDropoffText).HasMaxLength(RideshareLimits.KeyText);
				entity.Property(e => e.PortalUrl).HasMaxLength(ScheduledReportLimits.Url);
				entity.HasIndex(e => e.CompanyId).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareReminderSetting>(entity =>
			{
				entity.ToTable("rideshare_reminder_setting", t =>
				{
					t.HasCheckConstraint("CK_rideshare_reminder_setting_Reminder", $"\"ReminderId\" BETWEEN {RideshareReminder.Made} AND {RideshareReminder.Fuel}");
					t.HasCheckConstraint("CK_rideshare_reminder_setting_Amount", $"\"Amount\" BETWEEN 0 AND {RideshareLimits.MaxAmount}");
					t.HasCheckConstraint("CK_rideshare_reminder_setting_Unit", $"\"UnitId\" BETWEEN {RideshareUnit.Hours} AND {RideshareUnit.Days}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.CompanyId, e.ReminderId }).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<RideshareNotice>(entity =>
			{
				entity.ToTable("rideshare_notice", t =>
				{
					t.HasCheckConstraint("CK_rideshare_notice_Reminder", $"\"ReminderId\" BETWEEN {RideshareReminder.Made} AND {RideshareReminder.Fuel}");
					t.HasCheckConstraint("CK_rideshare_notice_Status", $"\"EmailStatusId\" BETWEEN {ReportEmailStatus.Waiting} AND {ReportEmailStatus.Canceled}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.EmailRef).HasMaxLength(ScheduledReportLimits.EmailRef);
				entity.Property(e => e.Problem).HasMaxLength(ScheduledReportLimits.Problem);
				entity.HasIndex(e => new { e.ReservationId, e.ReminderId, e.DriverUserId, e.DueDate }).IsUnique();
				entity.HasIndex(e => new { e.EmailStatusId, e.DueDate });
				entity.HasOne<RideshareReservation>().WithMany().HasForeignKey(e => e.ReservationId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DriverUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
