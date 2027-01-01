using Microsoft.EntityFrameworkCore;

using db_model.AppStructure;
using db_model.Companies;
using db_model.Permissions;
using exs.modelCommons.AppStructure;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createAppStructureModel(ModelBuilder modelBuilder)
		{
			// SessionClientInfo is a complex type embedded in UserSession.ClientInfo
			// (see createUserModel), not a standalone table — nothing to register here for it.

			modelBuilder.Entity<ClientApplication>(entity =>
			{
				entity.ToTable("client_application");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
			});
			modelBuilder.Entity<ApplicationPage>(entity =>
			{
				// Every page has a file, except an alias: it opens the file of its target page.
				entity.ToTable("application_page", t => t.HasCheckConstraint("CK_application_page_component_path", "\"CodeComponentPath\" IS NOT NULL OR \"AliasPageId\" IS NOT NULL"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// A page is its file's path inside one client application.
				entity.HasIndex(e => new { e.ClientApplicationId, e.Path }).IsUnique().HasDatabaseName("UX_application_page_path");
				entity.HasIndex(e => e.AliasPageId);
				entity.HasOne<ApplicationPage>().WithMany().HasForeignKey(e => e.AliasPageId).OnDelete(DeleteBehavior.SetNull);
			});
			modelBuilder.Entity<ApplicationMenu>(entity =>
			{
				entity.ToTable("application_menu");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
			});
			modelBuilder.Entity<ApplicationMenuItem>(entity =>
			{
				entity.ToTable("application_menu_item");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
			});
			modelBuilder.Entity<Role2MenuItem>(entity =>
			{
				entity.ToTable("role2menu_item");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// One row per role and item for the defaults (CompanyId null) and one per role, item and company otherwise. Two filtered
				// indexes because a null in a unique index counts as different from another null.
				entity.HasIndex(e => new { e.PermissionRoleId, e.ApplicationMenuItemId })
					.IsUnique()
					.HasFilter("\"CompanyId\" IS NULL")
					.HasDatabaseName("UX_role2menu_item_default");
				entity.HasIndex(e => new { e.PermissionRoleId, e.ApplicationMenuItemId, e.CompanyId })
					.IsUnique()
					.HasFilter("\"CompanyId\" IS NOT NULL")
					.HasDatabaseName("UX_role2menu_item_company");
			});
			modelBuilder.Entity<PermissionRole2ApplicationPage>(entity =>
			{
				entity.ToTable("permission_role2application_page");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasOne<PermissionRole>().WithMany().HasForeignKey(e => e.PermissionRoleId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<ApplicationPage>().WithMany().HasForeignKey(e => e.ApplicationPageId).OnDelete(DeleteBehavior.Cascade);
				// The same two filtered indexes as Role2MenuItem, for the same reason.
				entity.HasIndex(e => new { e.PermissionRoleId, e.ApplicationPageId })
					.IsUnique()
					.HasFilter("\"CompanyId\" IS NULL")
					.HasDatabaseName("UX_permission_role2application_page_default");
				entity.HasIndex(e => new { e.PermissionRoleId, e.ApplicationPageId, e.CompanyId })
					.IsUnique()
					.HasFilter("\"CompanyId\" IS NOT NULL")
					.HasDatabaseName("UX_permission_role2application_page_company");
			});
		}
	}
}
