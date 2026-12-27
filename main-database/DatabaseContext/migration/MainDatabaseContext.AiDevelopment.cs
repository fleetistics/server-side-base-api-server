using Microsoft.EntityFrameworkCore;

using db_model.AiDevelopment;
using db_model.AppStructure;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		// AI design sync: designs with their folders and updates (table prefix: ai_design), and what an update brings in (table prefix: aid_).
		private void createAiDevelopmentModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<AiDesign>(entity =>
			{
				entity.ToTable("ai_design");
				entity.HasKey(e => e.Id);
			});

			modelBuilder.Entity<AiDesignFolder>(entity =>
			{
				entity.ToTable("ai_design_folder");
				entity.HasKey(e => e.Id);
				entity.HasIndex(e => e.AiDesignId);
				entity.HasOne<AiDesign>().WithMany().HasForeignKey(e => e.AiDesignId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<AiDesignUpdate>(entity =>
			{
				entity.ToTable("ai_design_update");
				entity.HasKey(e => e.Id);
				entity.HasIndex(e => e.AiDesignId);
				entity.HasOne<AiDesign>().WithMany().HasForeignKey(e => e.AiDesignId).OnDelete(DeleteBehavior.Cascade);
			});

			// The update rows use NoAction: a design delete removes them and its updates in one statement.
			modelBuilder.Entity<aidComponent>(entity =>
			{
				entity.ToTable("aid_component");
				entity.HasKey(e => e.Id);
				entity.HasIndex(e => e.AiDesignId);
				entity.HasIndex(e => e.AiDesignUpdateId);
				entity.HasOne<AiDesign>().WithMany().HasForeignKey(e => e.AiDesignId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<AiDesignUpdate>().WithMany().HasForeignKey(e => e.AiDesignUpdateId).OnDelete(DeleteBehavior.NoAction);
			});

			modelBuilder.Entity<aidMenuItem>(entity =>
			{
				entity.ToTable("aid_menu_item");
				entity.HasKey(e => e.Id);
				entity.HasIndex(e => e.AiDesignId);
				entity.HasIndex(e => e.AiDesignUpdateId);
				entity.HasIndex(e => e.ApplicationMenuItemId);
				entity.HasOne<AiDesign>().WithMany().HasForeignKey(e => e.AiDesignId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<AiDesignUpdate>().WithMany().HasForeignKey(e => e.AiDesignUpdateId).OnDelete(DeleteBehavior.NoAction);
				entity.HasOne<ApplicationMenuItem>().WithMany().HasForeignKey(e => e.ApplicationMenuItemId).OnDelete(DeleteBehavior.SetNull);
			});

			modelBuilder.Entity<AidArea>(entity =>
			{
				entity.ToTable("aid_area");
				entity.HasKey(e => e.Id);
			});

			modelBuilder.Entity<aidRouteItem>(entity =>
			{
				entity.ToTable("aid_route_item");
				entity.HasKey(e => e.Id);
				entity.HasIndex(e => e.AiDesignId);
				entity.HasIndex(e => e.AiDesignUpdateId);
				entity.HasIndex(e => e.AiDesignAreaId);
				entity.HasOne<AiDesign>().WithMany().HasForeignKey(e => e.AiDesignId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<AiDesignUpdate>().WithMany().HasForeignKey(e => e.AiDesignUpdateId).OnDelete(DeleteBehavior.NoAction);
				entity.HasOne<AidArea>().WithMany().HasForeignKey(e => e.AiDesignAreaId).OnDelete(DeleteBehavior.SetNull);
			});

			// No unique index: replaced and removed links stay next to the active one.
			modelBuilder.Entity<AidComponent2ApplicationPage>(entity =>
			{
				entity.ToTable("aid_component2application_page");
				entity.HasKey(e => e.Id);
				entity.HasIndex(e => e.ApplicationPageId);
				entity.HasIndex(e => e.AidComponentId);
				entity.HasIndex(e => e.AidRouteItemId);
				entity.HasOne<ApplicationPage>().WithMany().HasForeignKey(e => e.ApplicationPageId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<aidComponent>().WithMany().HasForeignKey(e => e.AidComponentId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<aidRouteItem>().WithMany().HasForeignKey(e => e.AidRouteItemId).OnDelete(DeleteBehavior.SetNull);
			});
		}
	}
}
