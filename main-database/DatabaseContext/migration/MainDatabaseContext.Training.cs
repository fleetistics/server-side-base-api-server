using db_model.Companies;
using db_model.Training;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createTrainingModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<TrainingAttempt>(entity =>
			{
				entity.ToTable("training_attempt");
				entity.Property(e => e.CourseId).HasMaxLength(TrainingLimits.IdMax);
				entity.Property(e => e.Track).HasMaxLength(TrainingLimits.TrackMax);
				entity.Property(e => e.RequestId).HasMaxLength(TrainingLimits.RequestIdMax);
				entity.Property(e => e.CorrectCount).HasDefaultValue(0);
				entity.Property(e => e.Passed).HasDefaultValue(false);
				// One attempt per client key and person: a retried start returns the first one.
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.RequestId }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.CourseId });
				entity.HasIndex(e => new { e.CompanyId, e.FinishedAt });
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<TrainingAnswer>(entity =>
			{
				entity.ToTable("training_answer");
				entity.Property(e => e.SlideId).HasMaxLength(TrainingLimits.IdMax);
				entity.Property(e => e.QuestionId).HasMaxLength(TrainingLimits.IdMax);
				// Answers are final: one row per question of an attempt.
				entity.HasIndex(e => new { e.AttemptId, e.SlideId, e.QuestionId }).IsUnique();
				entity.HasOne<TrainingAttempt>().WithMany().HasForeignKey(e => e.AttemptId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<TrainingFeedback>(entity =>
			{
				entity.ToTable("training_feedback");
				entity.Property(e => e.CourseId).HasMaxLength(TrainingLimits.IdMax);
				entity.Property(e => e.SlideId).HasMaxLength(TrainingLimits.IdMax);
				entity.Property(e => e.Kind).HasMaxLength(TrainingLimits.TrackMax);
				entity.Property(e => e.Message).HasMaxLength(TrainingLimits.MessageMax);
				entity.Property(e => e.Status).HasMaxLength(TrainingLimits.TrackMax).HasDefaultValue(TrainingFeedbackStatus.New);
				entity.Property(e => e.AdminNote).HasMaxLength(TrainingLimits.AdminNoteMax);
				entity.Property(e => e.RequestId).HasMaxLength(TrainingLimits.RequestIdMax);
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.RequestId }).IsUnique();
				entity.HasIndex(e => new { e.Status, e.CreatedAt });
				entity.HasIndex(e => e.UpdatedByUserId);   // FK index
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.SetNull);
			});
		}
	}
}
