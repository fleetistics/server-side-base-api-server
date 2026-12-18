using db_model.AuditLogs;
using db_model.Companies;
using db_model.UserManagement;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createAuditLogsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<AuditActionTypeCategory>(entity =>
			{
				entity.ToTable("audit_action_type_category");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AuditActionTypeCategory { Id = AuditActionTypeCategory.Authentication, Name = "Authentication" },
					new AuditActionTypeCategory { Id = AuditActionTypeCategory.Settings, Name = "Settings" },
					new AuditActionTypeCategory { Id = AuditActionTypeCategory.UserManagement, Name = "User Mgmt" },
					new AuditActionTypeCategory { Id = AuditActionTypeCategory.DataExport, Name = "Data & Export" },
					new AuditActionTypeCategory { Id = AuditActionTypeCategory.Records, Name = "Records" },
					new AuditActionTypeCategory { Id = AuditActionTypeCategory.System, Name = "System" });
			});

			modelBuilder.Entity<AuditActionType>(entity =>
			{
				entity.ToTable("audit_action_type");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(60);
				entity.HasIndex(e => e.CategoryId);   // FK index
				entity.HasOne<AuditActionTypeCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
				entity.HasData(AuditActionTypeSeed.All());
			});

			modelBuilder.Entity<AuditLog>(entity =>
			{
				entity.ToTable("audit_log");
				entity.Property(e => e.Summary).HasMaxLength(AuditLogsConstants.SummaryMax);
				entity.Property(e => e.Details).HasColumnType("jsonb");
				entity.HasIndex(e => new { e.CompanyId, e.Date }).IsDescending(false, true);   // the page: one company, newest first
				entity.HasIndex(e => e.UserId);
				entity.HasIndex(e => e.AuditActionTypeId);
				entity.HasIndex(e => e.UserSessionId);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<UserSession>().WithMany().HasForeignKey(e => e.UserSessionId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AuditActionType>().WithMany().HasForeignKey(e => e.AuditActionTypeId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
