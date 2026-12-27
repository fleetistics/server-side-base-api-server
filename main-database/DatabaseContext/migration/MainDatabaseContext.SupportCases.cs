using db_model.SupportCases;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createSupportCasesModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<SupportCase>(entity =>
			{
				entity.ToTable("support_case", t =>
				{
					t.HasCheckConstraint("CK_support_case_best_time", $"\"BestTimeId\" BETWEEN 1 AND {SupportCaseBestTime.Max}");
					t.HasCheckConstraint("CK_support_case_category", $"\"CategoryId\" BETWEEN 1 AND {SupportCaseCategory.Max}");
					t.HasCheckConstraint("CK_support_case_priority", $"\"PriorityId\" BETWEEN 1 AND {SupportCasePriority.Max}");
					t.HasCheckConstraint("CK_support_case_status", $"\"StatusId\" BETWEEN 1 AND {SupportCaseStatus.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ContactName).HasMaxLength(SupportCaseLimits.Name);
				entity.Property(e => e.Email).HasMaxLength(SupportCaseLimits.Email);
				entity.Property(e => e.CcEmail).HasMaxLength(SupportCaseLimits.Email);
				entity.Property(e => e.Phone).HasMaxLength(SupportCaseLimits.Phone);
				entity.Property(e => e.TimeZone).HasMaxLength(SupportCaseLimits.TimeZone);
				entity.Property(e => e.Remark).HasMaxLength(SupportCaseLimits.Remark);
				entity.Property(e => e.Title).HasMaxLength(SupportCaseLimits.Title);
				entity.Property(e => e.Description).HasMaxLength(SupportCaseLimits.Description);
				entity.HasIndex(e => e.Number).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.RequestKey }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.LastActivityDate });
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.AssignedToUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SupportCaseMessage>(entity =>
			{
				entity.ToTable("support_case_message");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Body).HasMaxLength(SupportCaseLimits.Body);
				entity.HasIndex(e => new { e.CaseId, e.RequestKey }).IsUnique();
				entity.HasOne<SupportCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SupportCaseFile>(entity =>
			{
				entity.ToTable("support_case_file");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(100);
				entity.Property(e => e.OriginalName).HasMaxLength(SupportCaseLimits.FileName);
				entity.Property(e => e.ContentType).HasMaxLength(100);
				entity.HasIndex(e => e.CaseId);
				entity.HasOne<SupportCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SupportCaseChange>(entity =>
			{
				entity.ToTable("support_case_change", t => t.HasCheckConstraint("CK_support_case_change_kind", $"\"KindId\" BETWEEN 1 AND {SupportCaseChangeKind.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Reason).HasMaxLength(SupportCaseLimits.Reason);
				entity.HasIndex(e => e.CaseId);
				entity.HasOne<SupportCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.FromUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ToUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SupportCaseInternal>(entity =>
			{
				entity.ToTable("support_case_internal", t =>
				{
					t.HasCheckConstraint("CK_support_case_internal_tag", $"\"ColorTagId\" BETWEEN 1 AND {SupportCaseColorTag.Max}");
					t.HasCheckConstraint("CK_support_case_internal_step", $"\"NextStepId\" BETWEEN 1 AND {SupportCaseNextStep.Max}");
					t.HasCheckConstraint("CK_support_case_internal_department", $"\"DepartmentId\" BETWEEN 1 AND {SupportCaseDepartment.Max}");
					t.HasCheckConstraint("CK_support_case_internal_type", $"\"TypeId\" BETWEEN 1 AND {SupportCaseType.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ManufacturerCase).HasMaxLength(SupportCaseLimits.Internal);
				entity.Property(e => e.ShippingTicket).HasMaxLength(SupportCaseLimits.Internal);
				entity.Property(e => e.Installer).HasMaxLength(SupportCaseLimits.Internal);
				entity.Property(e => e.Memo).HasMaxLength(SupportCaseLimits.Memo);
				entity.HasIndex(e => e.CaseId).IsUnique();
				entity.HasOne<SupportCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SupportCaseNote>(entity =>
			{
				entity.ToTable("support_case_note");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Body).HasMaxLength(SupportCaseLimits.Body);
				entity.HasIndex(e => e.CaseId);
				entity.HasOne<SupportCase>().WithMany().HasForeignKey(e => e.CaseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
