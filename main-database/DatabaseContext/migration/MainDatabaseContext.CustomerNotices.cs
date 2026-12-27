using db_model.CustomerNotices;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createCustomerNoticesModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<UserNotification>(entity =>
			{
				entity.ToTable("user_notification", t =>
				{
					t.HasCheckConstraint("CK_user_notification_kind", $"\"KindId\" BETWEEN 1 AND {UserNotificationKind.Max}");
					t.HasCheckConstraint("CK_user_notification_severity", $"\"SeverityId\" BETWEEN 1 AND {NoticeSeverity.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.KindId, e.SourceId, e.CompanyId, e.UserId }).IsUnique();
				// The bell: company, person, newest first.
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.Id }).IsDescending(false, false, true);
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<CustomerNotice>(entity =>
			{
				entity.ToTable("customer_notice", t => t.HasCheckConstraint("CK_customer_notice_severity", $"\"SeverityId\" BETWEEN 1 AND {NoticeSeverity.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Title).HasMaxLength(CustomerNoticeLimits.Title);
				entity.Property(e => e.Body).HasMaxLength(CustomerNoticeLimits.Body);
				entity.Property(e => e.TemplateName).HasMaxLength(CustomerNoticeLimits.TemplateName);
				entity.Property(e => e.PortalUrl).HasMaxLength(CustomerNoticeLimits.Url);
				entity.HasIndex(e => e.RequestKey).IsUnique();
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SentByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.LiftedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<CustomerNoticeRecipient>(entity =>
			{
				entity.ToTable("customer_notice_recipient", t => t.HasCheckConstraint("CK_customer_notice_recipient_status", $"\"EmailStatusId\" BETWEEN 1 AND {NoticeEmailStatus.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.EmailRef).HasMaxLength(CustomerNoticeLimits.EmailRef);
				entity.Property(e => e.Problem).HasMaxLength(CustomerNoticeLimits.Problem);
				entity.HasIndex(e => new { e.NoticeId, e.CompanyId, e.UserId }).IsUnique();
				// The background service looks only for unfinished emails.
				entity.HasIndex(e => new { e.EmailStatusId, e.Id }).HasFilter($"\"EmailStatusId\" IN ({NoticeEmailStatus.Waiting}, {NoticeEmailStatus.Sending}, {NoticeEmailStatus.Accepted})");
				entity.HasOne<CustomerNotice>().WithMany().HasForeignKey(e => e.NoticeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.Companies.Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<CustomerNoticeTemplate>(entity =>
			{
				entity.ToTable("customer_notice_template", t => t.HasCheckConstraint("CK_customer_notice_template_severity", $"\"SeverityId\" BETWEEN 1 AND {NoticeSeverity.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(CustomerNoticeLimits.TemplateName).UseCollation(CaseInsensitiveCollation);
				entity.Property(e => e.Title).HasMaxLength(CustomerNoticeLimits.Title);
				entity.Property(e => e.Body).HasMaxLength(CustomerNoticeLimits.Body);
				entity.Property(e => e.Version).IsConcurrencyToken();
				entity.HasIndex(e => e.Name).IsUnique();
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
