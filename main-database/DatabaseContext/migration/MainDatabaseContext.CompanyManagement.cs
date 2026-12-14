using Microsoft.EntityFrameworkCore;
using db_model.Companies;
using db_model.CompanyManagement;
using db_model.Messages;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createCompanyManagementModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<KpiGoal>(entity =>
			{
				entity.ToTable("cmp_kpi_goal");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new KpiGoal { Id = KpiGoal.AtLeast, Name = "At least" },
					new KpiGoal { Id = KpiGoal.AtMost, Name = "At most" },
					new KpiGoal { Id = KpiGoal.Target, Name = "Target" });
			});

			modelBuilder.Entity<CannedMessage>(entity =>
			{
				entity.ToTable("cmp_canned_message", t =>
				{
					t.HasCheckConstraint("CK_cmp_canned_message_title_not_blank", "char_length(btrim(\"Title\")) > 0");
					t.HasCheckConstraint("CK_cmp_canned_message_message_not_blank", "char_length(btrim(\"Message\")) > 0");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Title).HasMaxLength(CannedMessageLimits.Title);
				entity.Property(e => e.Message).HasMaxLength(CannedMessageLimits.Message);
				// The title compares case-insensitively in the database (shared collation), so the service uses a plain == and never Contains on it.
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.Title).UseCollation(CaseInsensitiveCollation);
				}
				// The rule: no pre-check query, the service maps the violation. It starts with CompanyId, so it also serves the FK and the list.
				entity.HasIndex(e => new { e.CompanyId, e.Title }).IsUnique().HasDatabaseName("UX_cmp_canned_message_title");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<KpiStandard>(entity =>
			{
				entity.ToTable("cmp_kpi_standard", t =>
				{
					t.HasCheckConstraint("CK_cmp_kpi_standard_one_value", "\"NumberValue\" IS NULL OR \"TimeValue\" IS NULL");
					// Also refuses NaN (PostgreSQL sorts NaN above every number).
					// Formatted with the invariant culture: on a machine with a comma decimal separator "{x:0.00}" wrote 1000000,00, invalid SQL (fix of 14 Dec 2026, approved).
					t.HasCheckConstraint("CK_cmp_kpi_standard_number_range", FormattableString.Invariant($"\"NumberValue\" IS NULL OR (\"NumberValue\" >= 0 AND \"NumberValue\" <= {KpiStandardLimits.MaxNumber:0})"));
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.KpiKey).HasMaxLength(KpiStandardLimits.KpiKey);
				entity.Property(e => e.Unit).HasMaxLength(KpiStandardLimits.Unit);
				// One row per KPI per company. It starts with CompanyId, so it also serves the FK and the list.
				entity.HasIndex(e => new { e.CompanyId, e.KpiKey }).IsUnique().HasDatabaseName("UX_cmp_kpi_standard_kpi");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				// EF adds the default FK index IX_cmp_kpi_standard_GoalId (kept).
				entity.HasOne<KpiGoal>().WithMany().HasForeignKey(e => e.GoalId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<Link>(entity =>
			{
				entity.ToTable("cmp_link", t =>
				{
					t.HasCheckConstraint("CK_cmp_link_name_not_blank", "char_length(btrim(\"Name\")) > 0");
					// The service's URL rule is the real check; this is the backstop for anything that writes around it.
					t.HasCheckConstraint("CK_cmp_link_url", "\"Url\" ~* '^https?://[^/?#[:space:]]'");
					t.HasCheckConstraint("CK_cmp_link_expiration_range", "\"ExpirationDate\" IS NULL OR \"ExpirationDate\" BETWEEN '1900-01-01' AND '2199-12-31'");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(LinkLimits.Name);
				entity.Property(e => e.Url).HasMaxLength(LinkLimits.Url);
				entity.Property(e => e.Description).HasMaxLength(LinkLimits.Description);
				entity.HasIndex(e => e.CompanyId);   // FK index and the list query
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<Broadcast>(entity =>
			{
				entity.ToTable("cmp_broadcast", t =>
				{
					t.HasCheckConstraint("CK_cmp_broadcast_message_not_blank", "char_length(btrim(\"Message\")) > 0");
					t.HasCheckConstraint("CK_cmp_broadcast_recipients", "\"RecipientCount\" >= 1");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Message).HasMaxLength(BroadcastLimits.Message);
				// The newest-first history of a company, and the FK index.
				entity.HasIndex(e => new { e.CompanyId, e.Id }).HasDatabaseName("IX_cmp_broadcast_company");
				// One log row per message; it also serves the FK.
				entity.HasIndex(e => e.UserMessageId).IsUnique().HasDatabaseName("UX_cmp_broadcast_message");
				entity.HasIndex(e => e.SenderUserId);   // FK index
				// All Restrict: users and companies are soft-deleted and a message is never deleted.
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SenderUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<UserMessage>().WithMany().HasForeignKey(e => e.UserMessageId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
