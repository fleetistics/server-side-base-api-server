using Microsoft.EntityFrameworkCore;

using db_model.Messages;
using db_model.Team;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createMessageModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<UserMessage>(entity =>
			{
				entity.ToTable("user_message");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasMany(e => e.UserMessage2Users).WithOne().HasForeignKey(e => e.UserMessageId);
			entity.Property(e => e.Subject).HasMaxLength(200);
			entity.HasOne<UserMessageCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
			entity.HasOne<UserMessagePriority>().WithMany().HasForeignKey(e => e.PriorityId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<UserMessage2User>(entity =>
			{
				entity.ToTable("user_message2user");
				entity.HasKey(e => new { e.UserMessageId, e.UserId });
			});
			modelBuilder.Entity<UserMessageCategory>(entity => { entity.ToTable("user_message_category"); entity.HasKey(e => e.Id); entity.Property(e => e.Id).ValueGeneratedNever(); });
			modelBuilder.Entity<UserMessagePriority>(entity => { entity.ToTable("user_message_priority"); entity.HasKey(e => e.Id); entity.Property(e => e.Id).ValueGeneratedNever(); });
			modelBuilder.Entity<UserMessageStatus>(entity =>
			{
				entity.ToTable("user_message_status");
				entity.HasKey(e => e.Id);
			});
			modelBuilder.Entity<UserMessage2UserStatus>(entity =>
			{
				entity.ToTable("user_message2user_status");
				entity.HasKey(e => e.Id);
			});

			modelBuilder.Entity<TeamActivity>(entity =>
			{
				entity.ToTable("team_activity");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasMany(e => e.TeamActivity2Users).WithOne().HasForeignKey(e => e.TeamActivityId);
			});
			modelBuilder.Entity<TeamActivity2User>(entity =>
			{
				entity.ToTable("team_activity2user");
				entity.HasKey(e => new { e.TeamActivityId, e.UserId });
			});
			modelBuilder.Entity<TeamActivityType>(entity =>
			{
				entity.ToTable("team_activity_type");
				entity.HasKey(e => e.Id);
			});
		}
	}
}
