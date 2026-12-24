using Microsoft.EntityFrameworkCore;

using db_model.AiDevelopment;
using db_model.AppDevelopment;
using db_model.AppStructure;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		// Development work items (table prefix: dev_work_item) and their links to application pages and AI design parts.
		private void createAppDevelopmentModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<DevWorkItem>(entity =>
			{
				entity.ToTable("dev_work_item");
				entity.HasKey(e => e.Id);
			});

			modelBuilder.Entity<DevWorkItem2AppPage>(entity =>
			{
				entity.ToTable("dev_work_item2app_page");
				entity.HasKey(e => new { e.DevWorkItemId, e.ApplicationPageId });
				entity.HasIndex(e => e.ApplicationPageId);
				entity.HasOne<DevWorkItem>().WithMany().HasForeignKey(e => e.DevWorkItemId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<ApplicationPage>().WithMany().HasForeignKey(e => e.ApplicationPageId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<DevWorkItem2aidComponent>(entity =>
			{
				entity.ToTable("dev_work_item2aid_component");
				entity.HasKey(e => new { e.DevWorkItemId, e.AidComponentId });
				entity.HasIndex(e => e.AidComponentId);
				entity.HasOne<DevWorkItem>().WithMany().HasForeignKey(e => e.DevWorkItemId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<aidComponent>().WithMany().HasForeignKey(e => e.AidComponentId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<DevWorkItem2aidRouteItem>(entity =>
			{
				entity.ToTable("dev_work_item2aid_route_item");
				entity.HasKey(e => new { e.DevWorkItemId, e.AidRouteItemId });
				entity.HasIndex(e => e.AidRouteItemId);
				entity.HasOne<DevWorkItem>().WithMany().HasForeignKey(e => e.DevWorkItemId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<aidRouteItem>().WithMany().HasForeignKey(e => e.AidRouteItemId).OnDelete(DeleteBehavior.Cascade);
			});
		}
	}
}
