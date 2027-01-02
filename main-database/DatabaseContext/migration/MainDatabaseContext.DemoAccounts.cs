using db_model.Companies;
using db_model.DemoAccounts;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createDemoAccountsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<DemoAccount>(entity =>
			{
				entity.ToTable("demo_account");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Industry).HasMaxLength(DemoLimits.Industry);
				entity.Property(e => e.Sector).HasMaxLength(DemoLimits.Industry);
				entity.Property(e => e.SectorOther).HasMaxLength(DemoLimits.SectorOther);
				entity.Property(e => e.Description).HasMaxLength(DemoLimits.Description);
				entity.Property(e => e.Place).HasMaxLength(DemoLimits.Place);
				entity.Property(e => e.ContactName).HasMaxLength(DemoLimits.ContactName);
				entity.Property(e => e.ContactEmail).HasMaxLength(DemoLimits.ContactEmail);
				entity.HasIndex(e => e.CompanyId).IsUnique().HasDatabaseName("UX_demo_account_company");
				entity.HasIndex(e => e.RequestKey).IsUnique().HasDatabaseName("UX_demo_account_request");
				entity.HasIndex(e => new { e.OwnerCompanyId, e.StateId }).HasDatabaseName("IX_demo_account_owner");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_demo_account_CreatedByUserId");
				entity.HasIndex(e => e.EndedByUserId).HasDatabaseName("IX_demo_account_EndedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.EndedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<DemoAccountMember>(entity =>
			{
				entity.ToTable("demo_account_member");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.DemoAccountId, e.UserId }).IsUnique().HasDatabaseName("UX_demo_account_member");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_demo_account_member_UserId");
				entity.HasOne<DemoAccount>().WithMany().HasForeignKey(e => e.DemoAccountId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<DemoAccountEvent>(entity =>
			{
				entity.ToTable("demo_account_event");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Note).HasMaxLength(DemoLimits.Note);
				entity.HasIndex(e => new { e.DemoAccountId, e.Id }).HasDatabaseName("IX_demo_account_event_account");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_demo_account_event_UserId");
				entity.HasOne<DemoAccount>().WithMany().HasForeignKey(e => e.DemoAccountId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<DemoAccountSettings>(entity =>
			{
				entity.ToTable("demo_account_settings");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.OwnerCompanyId).IsUnique().HasDatabaseName("UX_demo_account_settings_owner");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.OwnerCompanyId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
