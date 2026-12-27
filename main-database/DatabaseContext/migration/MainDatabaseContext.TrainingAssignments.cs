using db_model.Companies;
using db_model.Training;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createTrainingAssignmentsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<TrainingAssignment>(entity =>
			{
				entity.ToTable("training_assignment", t => t.HasCheckConstraint("CK_training_assignment_AudienceId", "\"AudienceId\" IN (1, 2, 3)"));
				entity.Property(e => e.CourseId).HasMaxLength(TrainingLimits.IdMax);
				entity.Property(e => e.CourseTitle).HasMaxLength(TrainingAssignmentLimits.Title);
				entity.HasIndex(e => new { e.CompanyId, e.CourseId, e.Id });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<TrainingAssignmentPerson>(entity =>
			{
				entity.ToTable("training_assignment_person");
				entity.HasKey(e => new { e.AssignmentId, e.UserId });
				entity.HasIndex(e => new { e.CompanyId, e.UserId });
				entity.HasOne<TrainingAssignment>().WithMany().HasForeignKey(e => e.AssignmentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<TrainingAssignmentChange>(entity =>
			{
				entity.ToTable("training_assignment_change", t => t.HasCheckConstraint("CK_training_assignment_change_KindId", "\"KindId\" IN (1, 2)"));
				entity.HasIndex(e => e.AssignmentId);
				entity.HasOne<TrainingAssignment>().WithMany().HasForeignKey(e => e.AssignmentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
