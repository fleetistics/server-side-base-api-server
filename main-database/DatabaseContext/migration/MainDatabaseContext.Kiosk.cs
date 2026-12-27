using db_model.Kiosk;
using db_model.TimeOff;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createKioskModel(ModelBuilder modelBuilder)
		{
			const string photo = "(\"PhotoFileName\" IS NULL) <> (\"NoPhotoReasonId\" IS NULL)";
			const string point = "(\"Latitude\" IS NULL AND \"Longitude\" IS NULL) OR (\"Latitude\" IS NOT NULL AND \"Longitude\" IS NOT NULL AND \"Latitude\" BETWEEN -90 AND 90 AND \"Longitude\" BETWEEN -180 AND 180)";
			var reasons = $"\"NoPhotoReasonId\" BETWEEN 1 AND {KioskNoPhoto.Max}";

			modelBuilder.Entity<KioskEntry>(entity =>
			{
				entity.ToTable("kiosk_entry", t =>
				{
					t.HasCheckConstraint("CK_kiosk_entry_action", $"\"ActionId\" BETWEEN 1 AND {KioskAction.Max}");
					t.HasCheckConstraint("CK_kiosk_entry_status", $"\"StatusId\" BETWEEN 1 AND {KioskStatus.Max}");
					t.HasCheckConstraint("CK_kiosk_entry_photo", photo);
					t.HasCheckConstraint("CK_kiosk_entry_reason", reasons);
					t.HasCheckConstraint("CK_kiosk_entry_point", point);
					t.HasCheckConstraint("CK_kiosk_entry_time_off", $"(\"ActionId\" = {KioskAction.Pto}) = (\"TimeOffRequestId\" IS NOT NULL)");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.PhotoFileName).HasMaxLength(100);
				entity.Property(e => e.StatusNote).HasMaxLength(KioskLimits.Note);
				entity.HasIndex(e => new { e.CompanyId, e.RequestKey }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.OccurredDate });
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.OccurredDate });
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.StatusByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<TimeOffRequest>().WithMany().HasForeignKey(e => e.TimeOffRequestId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<KioskEntryChange>(entity =>
			{
				entity.ToTable("kiosk_entry_change");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Note).HasMaxLength(KioskLimits.Note);
				entity.HasIndex(e => e.EntryId);
				entity.HasOne<KioskEntry>().WithMany().HasForeignKey(e => e.EntryId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<KioskGuestVisit>(entity =>
			{
				entity.ToTable("kiosk_guest_visit", t =>
				{
					t.HasCheckConstraint("CK_kiosk_guest_visit_photo", photo);
					t.HasCheckConstraint("CK_kiosk_guest_visit_reason", reasons);
					t.HasCheckConstraint("CK_kiosk_guest_visit_point", point);
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.GuestName).HasMaxLength(KioskLimits.Name);
				entity.Property(e => e.Visiting).HasMaxLength(KioskLimits.Name);
				entity.Property(e => e.PhotoFileName).HasMaxLength(100);
				entity.HasIndex(e => new { e.CompanyId, e.RequestKey }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.OccurredDate });
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
