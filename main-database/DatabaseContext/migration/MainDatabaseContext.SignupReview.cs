using db_model.SignupReview;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createSignupReviewModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<SignupReviewEntry>(entity =>
			{
				entity.ToTable("signup_review", t => t.HasCheckConstraint("CK_signup_review_status", "\"StatusId\" BETWEEN 0 AND 2"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Reason).HasMaxLength(SignupReviewLimits.Reason);
				entity.HasIndex(e => e.UserId).IsUnique().HasDatabaseName("UX_signup_review_user");
				entity.HasIndex(e => e.DecidedByUserId).HasDatabaseName("IX_signup_review_DecidedByUserId");
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DecidedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SignupReviewEvent>(entity =>
			{
				entity.ToTable("signup_review_event");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Text).HasMaxLength(SignupReviewLimits.Note);
				entity.HasIndex(e => new { e.UserId, e.Id }).HasDatabaseName("IX_signup_review_event_user");
				entity.HasIndex(e => e.ByUserId).HasDatabaseName("IX_signup_review_event_ByUserId");
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SignupCompetitorDomain>(entity =>
			{
				entity.ToTable("signup_competitor_domain");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Domain).HasMaxLength(SignupReviewLimits.Domain);
				entity.HasIndex(e => e.Domain).IsUnique().HasDatabaseName("UX_signup_competitor_domain");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_signup_competitor_domain_CreatedByUserId");
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<SignupReviewStart>(entity =>
			{
				entity.ToTable("signup_review_start");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
			});
		}
	}
}
