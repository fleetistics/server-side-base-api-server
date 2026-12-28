using db_model.ScheduledReports;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createScheduledReportsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<ReportSchedule>(entity =>
			{
				entity.ToTable("report_schedule", t =>
				{
					t.HasCheckConstraint("CK_report_schedule_report", $"\"ReportId\" BETWEEN 1 AND {ScheduledReportKind.Max}");
					t.HasCheckConstraint("CK_report_schedule_cadence", $"\"CadenceId\" BETWEEN 1 AND {ReportCadence.Max}");
					t.HasCheckConstraint("CK_report_schedule_weekday", "\"Weekday\" BETWEEN 0 AND 6");
					t.HasCheckConstraint("CK_report_schedule_month_day", "\"MonthDay\" BETWEEN 1 AND 28");
					t.HasCheckConstraint("CK_report_schedule_period", $"\"PeriodId\" BETWEEN 1 AND {ReportPeriod.Max}");
					t.HasCheckConstraint("CK_report_schedule_status", $"\"StatusId\" BETWEEN 1 AND {ReportScheduleStatus.Max}");
					t.HasCheckConstraint("CK_report_schedule_pause_reason", $"\"PauseReasonId\" BETWEEN 1 AND {ReportPauseReason.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ZoneId).HasMaxLength(ScheduledReportLimits.Zone);
				entity.Property(e => e.PortalUrl).HasMaxLength(ScheduledReportLimits.Url);
				// The company's list.
				entity.HasIndex(e => new { e.CompanyId, e.Id }).HasFilter("\"DeletedDate\" IS NULL");
				// The worker: what is due.
				entity.HasIndex(e => e.NextRun).HasFilter($"\"StatusId\" = {ReportScheduleStatus.Active} AND \"DeletedDate\" IS NULL");
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ResponsibleUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<ReportScheduleRecipient>(entity =>
			{
				entity.ToTable("report_schedule_recipient");
				entity.HasKey(e => new { e.ScheduleId, e.UserId });
				entity.HasIndex(e => new { e.CompanyId, e.UserId });
				entity.HasOne<ReportSchedule>().WithMany().HasForeignKey(e => e.ScheduleId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<ReportRun>(entity =>
			{
				entity.ToTable("report_run", t =>
				{
					t.HasCheckConstraint("CK_report_run_report", $"\"ReportId\" BETWEEN 1 AND {ScheduledReportKind.Max}");
					t.HasCheckConstraint("CK_report_run_status", $"\"StatusId\" BETWEEN 1 AND {ReportRunStatus.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ReportName).HasMaxLength(ScheduledReportLimits.Name);
				entity.Property(e => e.Frequency).HasMaxLength(ScheduledReportLimits.Frequency);
				entity.Property(e => e.ZoneId).HasMaxLength(ScheduledReportLimits.Zone);
				entity.Property(e => e.FileName).HasMaxLength(ScheduledReportLimits.FileName);
				entity.Property(e => e.Problem).HasMaxLength(ScheduledReportLimits.Problem);
				entity.Property(e => e.PortalUrl).HasMaxLength(ScheduledReportLimits.Url);
				// One run per planned time, also with two servers.
				entity.HasIndex(e => new { e.ScheduleId, e.PlannedTime }).IsUnique().HasFilter("NOT \"IsManual\"");
				// History of a company and of one schedule, the newest first.
				entity.HasIndex(e => new { e.CompanyId, e.Id }).IsDescending(false, true);
				entity.HasIndex(e => new { e.CompanyId, e.ScheduleId, e.Id }).IsDescending(false, false, true);
				// The worker: files still to be made.
				entity.HasIndex(e => new { e.NextAttempt, e.Id }).HasFilter($"\"StatusId\" = {ReportRunStatus.Waiting}");
				entity.HasIndex(e => e.Id).HasDatabaseName("IX_report_run_delivering").HasFilter($"\"StatusId\" = {ReportRunStatus.Delivering}");
				entity.HasOne<ReportSchedule>().WithMany().HasForeignKey(e => e.ScheduleId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<ReportRunRecipient>(entity =>
			{
				entity.ToTable("report_run_recipient", t => t.HasCheckConstraint("CK_report_run_recipient_status", $"\"EmailStatusId\" BETWEEN 1 AND {ReportEmailStatus.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(ScheduledReportLimits.Name);
				entity.Property(e => e.EmailRef).HasMaxLength(ScheduledReportLimits.EmailRef);
				entity.Property(e => e.Problem).HasMaxLength(ScheduledReportLimits.Problem);
				entity.HasIndex(e => new { e.RunId, e.UserId }).IsUnique();
				// The delivery looks only for unfinished emails.
				entity.HasIndex(e => new { e.EmailStatusId, e.Id }).HasFilter($"\"EmailStatusId\" IN ({ReportEmailStatus.Waiting}, {ReportEmailStatus.Sending}, {ReportEmailStatus.Accepted})");
				entity.HasOne<ReportRun>().WithMany().HasForeignKey(e => e.RunId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
