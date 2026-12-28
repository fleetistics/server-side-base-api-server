using db_model.CitizenManager;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.Jobs;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createCitizenManagerModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<CitizenCase>(entity =>
			{
				entity.ToTable("citizen_case", t =>
				{
					t.HasCheckConstraint("CK_citizen_case_Priority", $"\"PriorityId\" BETWEEN {CitizenPriority.Low} AND {CitizenPriority.Urgent}");
					t.HasCheckConstraint("CK_citizen_case_Status", $"\"StatusId\" BETWEEN {CitizenStatus.New} AND {CitizenStatus.Closed}");
					t.HasCheckConstraint("CK_citizen_case_Source", $"\"SourceId\" BETWEEN {CitizenSource.Web} AND {CitizenSource.Staff}");
					t.HasCheckConstraint("CK_citizen_case_Anonymous", "NOT \"IsAnonymous\" OR (\"ReporterName\" IS NULL AND \"ReporterEmail\" IS NULL AND \"ReporterPhone\" IS NULL)");
					t.HasCheckConstraint("CK_citizen_case_Staff", $"\"SourceId\" <> {CitizenSource.Staff} OR \"CreatedByUserId\" IS NOT NULL");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.CategoryCode).HasMaxLength(CitizenLimits.Code);
				entity.Property(e => e.SubCode).HasMaxLength(CitizenLimits.Code);
				entity.Property(e => e.Description).HasMaxLength(CitizenLimits.Description);
				entity.Property(e => e.Location).HasMaxLength(CitizenLimits.Location);
				entity.Property(e => e.Point).HasColumnType("geometry (Point, 4326)");
				entity.Property(e => e.ReporterName).HasMaxLength(CitizenLimits.Name);
				entity.Property(e => e.ReporterEmail).HasMaxLength(CitizenLimits.Email);
				entity.Property(e => e.ReporterPhone).HasMaxLength(CitizenLimits.Phone);
				entity.Property(e => e.DepartmentCode).HasMaxLength(CitizenLimits.Code);
				entity.HasIndex(e => new { e.CompanyId, e.Year, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.StatusId });
				entity.HasIndex(e => new { e.CompanyId, e.CreationDate });
				entity.HasIndex(e => e.JobId).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Job>().WithMany().HasForeignKey(e => e.JobId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CitizenCaseEvent>(entity =>
			{
				entity.ToTable("citizen_case_event", t => t.HasCheckConstraint("CK_citizen_case_event_Type", $"\"TypeId\" BETWEEN {CitizenEventType.Created} AND {CitizenEventType.Job}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.OldCode).HasMaxLength(CitizenLimits.Code);
				entity.Property(e => e.NewCode).HasMaxLength(CitizenLimits.Code);
				entity.Property(e => e.Note).HasMaxLength(CitizenLimits.Note);
				entity.HasIndex(e => e.CaseId);
				entity.HasOne<CitizenCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CitizenCaseFile>(entity =>
			{
				entity.ToTable("citizen_case_file", t => t.HasCheckConstraint("CK_citizen_case_file_kind", $"\"KindId\" BETWEEN 1 AND {IncidentFileKind.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(IncidentLimits.FileName);
				entity.Property(e => e.OriginalName).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.ContentType).HasMaxLength(IncidentLimits.ContentType);
				entity.HasIndex(e => e.FileName).IsUnique();
				entity.HasIndex(e => e.CaseId);
				entity.HasOne<CitizenCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CitizenReportForm>(entity =>
			{
				entity.ToTable("citizen_report_form");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Title).HasMaxLength(CitizenReportFormLimits.Title);
				entity.Property(e => e.Introduction).HasMaxLength(CitizenReportFormLimits.Introduction);
				entity.Property(e => e.Key).HasMaxLength(CitizenReportFormLimits.Key);
				entity.HasIndex(e => e.CompanyId).IsUnique();
				entity.HasIndex(e => e.Key).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CitizenReportSubmission>(entity =>
			{
				entity.ToTable("citizen_report_submission");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.CompanyId, e.SubmissionId }).IsUnique();
				entity.HasIndex(e => e.CaseId).IsUnique();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CitizenCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
