using db_model.Assets;
using db_model.FleetManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createFleetManagementModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<FleetGroup>(entity =>
			{
				var colors = string.Join(", ", FleetGroupColors.All.Select(c => $"'{c}'"));
				entity.ToTable("fleet_group", t => t.HasCheckConstraint("CK_fleet_group_color", $"\"Color\" IN ({colors})"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(FleetGroupLimits.Name);
				entity.Property(e => e.Description).HasMaxLength(FleetGroupLimits.Description);
				entity.Property(e => e.Color).HasMaxLength(FleetGroupLimits.Color);
				entity.HasIndex(e => e.CompanyId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetGroup2CompanyAsset>(entity =>
			{
				entity.ToTable("fleet_group2company_asset");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// Stricter than the usual unique pair index on a link table: an asset is in at most one group, also for simultaneous moves.
				// The assign upsert names this column in ON CONFLICT.
				entity.HasIndex(e => e.CompanyAssetId).IsUnique().HasDatabaseName("UX_fleet_group2company_asset_asset");
				entity.HasIndex(e => e.FleetGroupId);
				entity.HasOne<FleetGroup>().WithMany().HasForeignKey(e => e.FleetGroupId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
			});
		}
	}
}
