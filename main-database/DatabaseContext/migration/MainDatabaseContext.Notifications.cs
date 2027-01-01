using db_model.Notifications;
using db_model.SupportCases;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createNotificationsModel(ModelBuilder modelBuilder)
		{
			var events = $"\"EventId\" BETWEEN 1 AND {NotificationEvent.Max}";

			modelBuilder.Entity<NotificationSettings>(entity =>
			{
				entity.ToTable("notification_settings");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.PortalUrl).HasMaxLength(NotificationLimits.Url);
				entity.HasIndex(e => e.CompanyId).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<NotificationRule>(entity =>
			{
				entity.ToTable("notification_rule", t => t.HasCheckConstraint("CK_notification_rule_event", events));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.CompanyId, e.EventId }).IsUnique();
				// The background service looks only for rules that are on.
				entity.HasIndex(e => e.NextCheckDate).HasFilter("\"BellOn\" OR \"EmailOn\"");
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<NotificationRulePerson>(entity =>
			{
				entity.ToTable("notification_rule_person", t => t.HasCheckConstraint("CK_notification_rule_person_event", events));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.CompanyId, e.EventId, e.UserId }).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<NotificationState>(entity =>
			{
				entity.ToTable("notification_state", t =>
				{
					t.HasCheckConstraint("CK_notification_state_event", events);
					t.HasCheckConstraint("CK_notification_state_state", $"\"StateId\" BETWEEN 1 AND {NotificationReported.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Cycle).HasMaxLength(NotificationLimits.Cycle);
				entity.HasIndex(e => new { e.CompanyId, e.EventId, e.SubjectId }).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<CompanyNotice>(entity =>
			{
				entity.ToTable("company_notice", t => t.HasCheckConstraint("CK_company_notice_event", $"\"EventId\" BETWEEN 1 AND {NotificationEvent.SalesQuoteAccepted}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Title).HasMaxLength(NotificationLimits.Title);
				entity.HasIndex(e => new { e.CompanyId, e.CreationDate });
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<NotificationEmail>(entity =>
			{
				entity.ToTable("notification_email", t =>
				{
					t.HasCheckConstraint("CK_notification_email_source", "(\"NoticeId\" IS NULL) <> (\"ReminderId\" IS NULL)");
					t.HasCheckConstraint("CK_notification_email_person", "\"NoticeId\" IS NULL OR \"UserId\" IS NOT NULL");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.EmailRef).HasMaxLength(NotificationLimits.EmailRef);
				entity.Property(e => e.Problem).HasMaxLength(NotificationLimits.Problem);
				entity.HasIndex(e => new { e.NoticeId, e.UserId }).IsUnique();
				entity.HasIndex(e => new { e.ReminderId, e.Id });
				// The background service looks only for unfinished emails.
				entity.HasIndex(e => new { e.EmailStatusId, e.Id });
				entity.HasOne<CompanyNotice>().WithMany().HasForeignKey(e => e.NoticeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<SupportCaseReminder>().WithMany().HasForeignKey(e => e.ReminderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<ReminderTemplate>(entity =>
			{
				entity.ToTable("reminder_template", t => t.HasCheckConstraint("CK_reminder_template_category", $"\"CategoryId\" BETWEEN 1 AND {ReminderCategory.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(NotificationLimits.TemplateName).UseCollation(CaseInsensitiveCollation);
				entity.Property(e => e.Subject).HasMaxLength(NotificationLimits.Subject);
				entity.Property(e => e.Text).HasMaxLength(NotificationLimits.Text);
				entity.HasIndex(e => new { e.CompanyId, e.Name }).IsUnique();
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SupportCaseReminder>(entity =>
			{
				entity.ToTable("support_case_reminder", t => t.HasCheckConstraint("CK_support_case_reminder_days",
					$"\"EveryDays\" BETWEEN {NotificationLimits.MinDays} AND {NotificationLimits.MaxDays}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Subject).HasMaxLength(NotificationLimits.Subject);
				entity.Property(e => e.Text).HasMaxLength(NotificationLimits.Text);
				entity.Property(e => e.PortalUrl).HasMaxLength(NotificationLimits.Url);
				entity.HasIndex(e => e.CaseId).IsUnique();
				entity.HasOne<SupportCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
