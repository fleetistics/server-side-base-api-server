using db_model.Assets;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Jobs;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createJobsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<JobRequest>(entity =>
			{
				entity.ToTable("job_request", t =>
				{
					t.HasCheckConstraint("CK_job_request_Source", "\"SourceId\" IN (1)");
					t.HasCheckConstraint("CK_job_request_Assessment", "(\"AssessmentDate\" IS NULL) = (\"AssessmentTime\" IS NULL)");
				});
				entity.Property(e => e.Title).HasMaxLength(JobLimits.Title);
				entity.Property(e => e.ContactName).HasMaxLength(JobLimits.Name);
				entity.Property(e => e.CompanyName).HasMaxLength(JobLimits.Name);
				entity.Property(e => e.SiteLabel).HasMaxLength(JobLimits.SiteLabel);
				entity.Property(e => e.Street).HasMaxLength(JobLimits.Street);
				entity.Property(e => e.City).HasMaxLength(JobLimits.City);
				entity.Property(e => e.State).HasMaxLength(JobLimits.State);
				entity.Property(e => e.Zip).HasMaxLength(JobLimits.Zip);
				entity.Property(e => e.Item).HasMaxLength(JobLimits.Item);
				entity.Property(e => e.Notes).HasMaxLength(JobLimits.Notes);
				entity.Property(e => e.Findings).HasMaxLength(JobLimits.Findings);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.ReceivedDate });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ContactUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.ContactCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.AssessmentUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<JobRequestEvent>(entity =>
			{
				entity.ToTable("job_request_event", t =>
				{
					t.HasCheckConstraint("CK_job_request_event_TypeId", "\"TypeId\" BETWEEN 1 AND 9");
				});
				entity.Property(e => e.Note).HasMaxLength(JobLimits.Note);
				entity.HasOne<JobRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<Job>(entity =>
			{
				entity.ToTable("job", t =>
				{
					t.HasCheckConstraint("CK_job_Ids", "\"KindId\" IN (1, 2) AND \"StepId\" BETWEEN 1 AND 14 AND (\"HeldFromStepId\" IS NULL OR \"HeldFromStepId\" BETWEEN 1 AND 14)");
					t.HasCheckConstraint("CK_job_Amounts", "\"DurationMinutes\" BETWEEN 1 AND 60000 AND \"Total\" >= 0");
				});
				entity.Property(e => e.Title).HasMaxLength(JobLimits.Title);
				entity.Property(e => e.ContactName).HasMaxLength(JobLimits.Name);
				entity.Property(e => e.CompanyName).HasMaxLength(JobLimits.Name);
				entity.Property(e => e.SiteLabel).HasMaxLength(JobLimits.SiteLabel);
				entity.Property(e => e.Street).HasMaxLength(JobLimits.Street);
				entity.Property(e => e.City).HasMaxLength(JobLimits.City);
				entity.Property(e => e.State).HasMaxLength(JobLimits.State);
				entity.Property(e => e.Zip).HasMaxLength(JobLimits.Zip);
				entity.Property(e => e.Item).HasMaxLength(JobLimits.Item);
				entity.Property(e => e.HoldReason).HasMaxLength(JobLimits.Note);
				entity.Property(e => e.Scope).HasMaxLength(JobLimits.Scope);
				entity.Property(e => e.Total).HasPrecision(18, 2);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => e.RequestId).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.StepId });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ContactUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.ContactCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.AssigneeUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.SetNull);
				entity.HasOne<JobRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<JobLine>(entity =>
			{
				entity.ToTable("job_line", t =>
				{
					t.HasCheckConstraint("CK_job_line_Amounts", "\"Quantity\" > 0 AND \"Rate\" >= 0 AND \"Amount\" >= 0");
				});
				entity.Property(e => e.Text).HasMaxLength(JobLimits.LineText);
				entity.Property(e => e.Quantity).HasPrecision(18, 2);
				entity.Property(e => e.Rate).HasPrecision(18, 2);
				entity.Property(e => e.Amount).HasPrecision(18, 2);
				entity.HasOne<Job>().WithMany().HasForeignKey(e => e.JobId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<JobEvent>(entity =>
			{
				entity.ToTable("job_event", t =>
				{
					t.HasCheckConstraint("CK_job_event_Ids", "\"TypeId\" IN (1, 2, 3) AND (\"FromStepId\" IS NULL OR \"FromStepId\" BETWEEN 1 AND 14) AND (\"ToStepId\" IS NULL OR \"ToStepId\" BETWEEN 1 AND 14)");
				});
				entity.Property(e => e.Note).HasMaxLength(JobLimits.Note);
				entity.HasOne<Job>().WithMany().HasForeignKey(e => e.JobId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<JobQuoteInfo>(entity =>
			{
				entity.ToTable("job_quote_info");
				entity.HasKey(e => e.DocumentId);
				entity.Property(e => e.DocumentId).ValueGeneratedNever();
				entity.Property(e => e.Title).HasMaxLength(JobLimits.Title);
				entity.Property(e => e.Item).HasMaxLength(JobLimits.Item);
				entity.HasIndex(e => e.RequestId);
				entity.HasOne<BillingDocument>().WithOne().HasForeignKey<JobQuoteInfo>(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<JobRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<JobQuoteEvent>(entity =>
			{
				entity.ToTable("job_quote_event", t =>
				{
					t.HasCheckConstraint("CK_job_quote_event_TypeId", "\"TypeId\" BETWEEN 1 AND 6");
				});
				entity.Property(e => e.Note).HasMaxLength(JobLimits.Note);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<JobTask>(entity =>
			{
				entity.ToTable("job_task", t =>
				{
					t.HasCheckConstraint("CK_job_task_Ids", "\"TypeId\" BETWEEN 1 AND 5 AND \"PriorityId\" BETWEEN 1 AND 3 AND \"StatusId\" BETWEEN 1 AND 3");
					t.HasCheckConstraint("CK_job_task_Done", "(\"DoneByUserId\" IS NOT NULL) = (\"StatusId\" = 3) AND (\"DoneDate\" IS NOT NULL) = (\"StatusId\" = 3)");
				});
				entity.Property(e => e.Title).HasMaxLength(JobLimits.Title);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => e.JobId);
				entity.HasIndex(e => new { e.CompanyId, e.StatusId, e.DueDate });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Job>().WithMany().HasForeignKey(e => e.JobId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.AssigneeUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DoneByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<JobCounter>(entity =>
			{
				entity.ToTable("job_counter", t =>
				{
					t.HasCheckConstraint("CK_job_counter_Kind", "\"Kind\" IN (1, 2)");
				});
				entity.HasKey(e => new { e.CompanyId, e.Kind });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<ChecklistTemplate>(entity =>
			{
				entity.ToTable("checklist_template", t => t.HasCheckConstraint("CK_checklist_template_Applies", "\"AppliesId\" IN (1, 2)"));
				entity.Property(e => e.Name).HasMaxLength(ChecklistLimits.Name);
				entity.HasIndex(e => new { e.CompanyId, e.IsArchived });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<JobChecklist>(entity =>
			{
				entity.ToTable("job_checklist");
				entity.Property(e => e.Name).HasMaxLength(ChecklistLimits.Name);
				entity.HasIndex(e => new { e.JobId, e.TemplateId }).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Job>().WithMany().HasForeignKey(e => e.JobId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<ChecklistTemplate>().WithMany().HasForeignKey(e => e.TemplateId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasMany(e => e.Items).WithOne().HasForeignKey(e => e.JobChecklistId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<JobChecklistItem>(entity =>
			{
				entity.ToTable("job_checklist_item");
				entity.Property(e => e.Text).HasMaxLength(ChecklistLimits.Item);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.TickedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
