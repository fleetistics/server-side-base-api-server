using Microsoft.EntityFrameworkCore;
using db_model.AiAssistance;
using db_model.Companies;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createAiAssistanceModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<AiAssistant>(entity =>
			{
				entity.ToTable("ai_assistant");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AiAssistant { Id = AiAssistant.Bart, Name = "Ask Bart" },
					new AiAssistant { Id = AiAssistant.Agent, Name = "AI Agent" });
			});

			modelBuilder.Entity<AiRequestOutcome>(entity =>
			{
				entity.ToTable("ai_request_outcome");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AiRequestOutcome { Id = AiRequestOutcome.ModelAnswer, Name = "Model answer" },
					new AiRequestOutcome { Id = AiRequestOutcome.Verified, Name = "Verified" },
					new AiRequestOutcome { Id = AiRequestOutcome.BuiltIn, Name = "Built-in" },
					new AiRequestOutcome { Id = AiRequestOutcome.Fallback, Name = "Fallback" },
					new AiRequestOutcome { Id = AiRequestOutcome.Failed, Name = "Failed" });
			});

			modelBuilder.Entity<AiRequest>(entity =>
			{
				entity.ToTable("ai_request");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Question).HasMaxLength(AiRequestLimits.Question);
				entity.Property(e => e.ErrorCode).HasMaxLength(AiRequestLimits.ErrorCode);
				entity.Property(e => e.Model).HasMaxLength(AiRequestLimits.Model);
				entity.Property(e => e.Provider).HasMaxLength(AiRequestLimits.Provider);
				entity.Property(e => e.PromptVersion).HasMaxLength(AiRequestLimits.PromptVersion);
				// Staff lists (AI Query Log) and the company's own history: assistant, company, newest first. It starts with AssistantId because every query filters on it.
				entity.HasIndex(e => new { e.AssistantId, e.CompanyId, e.CreationDate });
				// The company FK, and per-company counts across assistants.
				entity.HasIndex(e => new { e.CompanyId, e.CreationDate });
				// A user's questions (the user profile in the AI Query Log).
				entity.HasIndex(e => e.UserId);
				// The retention delete runs on CreationDate alone (mf5 lesson: a large log without this index made the cleanup scan).
				entity.HasIndex(e => e.CreationDate);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AiAssistant>().WithMany().HasForeignKey(e => e.AssistantId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AiRequestOutcome>().WithMany().HasForeignKey(e => e.OutcomeId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<AiBartEntryKind>(entity =>
			{
				entity.ToTable("ai_bart_entry_kind");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AiBartEntryKind { Id = AiBartEntryKind.Question, Name = "Question" },
					new AiBartEntryKind { Id = AiBartEntryKind.Action, Name = "Action" });
			});

			modelBuilder.Entity<AiBartSource>(entity =>
			{
				entity.ToTable("ai_bart_source");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AiBartSource { Id = AiBartSource.Verified, Name = "Verified" },
					new AiBartSource { Id = AiBartSource.Model, Name = "AI" },
					new AiBartSource { Id = AiBartSource.BuiltIn, Name = "Built-in" });
			});

			modelBuilder.Entity<AiBartRating>(entity =>
			{
				entity.ToTable("ai_bart_rating");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AiBartRating { Id = AiBartRating.Up, Name = "Thumbs up" },
					new AiBartRating { Id = AiBartRating.Down, Name = "Thumbs down" });
			});

			modelBuilder.Entity<AiBartEntry>(entity =>
			{
				entity.ToTable("ai_bart_entry");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ConversationId).HasMaxLength(AiBartEntryLimits.ConversationId);
				entity.Property(e => e.Query).HasMaxLength(AiBartEntryLimits.Query);
				entity.Property(e => e.Response).HasMaxLength(AiBartEntryLimits.Response);
				entity.Property(e => e.ScreenPath).HasMaxLength(AiBartEntryLimits.ScreenPath);
				entity.Property(e => e.TargetLabel).HasMaxLength(AiBartEntryLimits.TargetLabel);
				entity.Property(e => e.TopicId).HasMaxLength(AiBartEntryLimits.TopicId);
				entity.Property(e => e.CorrectionText).HasMaxLength(AiBartEntryLimits.Correction);
				// The AI Query Log: newest first across companies (staff), filtered by rating or company.
				entity.HasIndex(e => e.CreationDate);
				entity.HasIndex(e => new { e.CompanyId, e.CreationDate });
				// One conversation, in order (the conversation view, the staff reply).
				entity.HasIndex(e => new { e.ConversationId, e.CreationDate });
				// A user's questions (the user profile in the AI Query Log); also the user FK.
				entity.HasIndex(e => e.UserId);
				// The training set: only rows that carry a correction.
				entity.HasIndex(e => e.CorrectionDate).HasFilter("\"CorrectionText\" IS NOT NULL");
				entity.HasIndex(e => e.AiRequestId);
				entity.HasIndex(e => e.CorrectionByUserId);
				entity.HasIndex(e => e.CorrectionCompanyId);
				entity.HasIndex(e => e.KindId);
				entity.HasIndex(e => e.SourceId);
				entity.HasIndex(e => e.RatingId);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AiBartEntryKind>().WithMany().HasForeignKey(e => e.KindId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AiBartSource>().WithMany().HasForeignKey(e => e.SourceId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AiBartRating>().WithMany().HasForeignKey(e => e.RatingId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AiRequest>().WithMany().HasForeignKey(e => e.AiRequestId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CorrectionByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CorrectionCompanyId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
