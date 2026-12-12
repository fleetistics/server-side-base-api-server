using Microsoft.EntityFrameworkCore;

using db_model.Companies;
using db_model.Map;
using mf.aiApi.mainDatabase.DatabaseContext.Configurations;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		// Company and the map state of GPS devices fed by the server-side-feeders. The feeders' own context
		// applies the same configurations (as excluded from its migrations); this context owns the tables.
		private void createFleetModel(ModelBuilder modelBuilder)
		{
			modelBuilder.ApplyConfiguration(new CompanyConfiguration());
			modelBuilder.ApplyConfiguration(new GpsDeviceMapStatusConfiguration());
			modelBuilder.ApplyConfiguration(new GpsDeviceActivityStatusConfiguration());
			modelBuilder.ApplyConfiguration(new GpsDeviceMapStateConfiguration());
			modelBuilder.ApplyConfiguration(new GpsDeviceStateDataConfiguration());
			modelBuilder.ApplyConfiguration(new GpsDeviceHourlyTotalConfiguration());
			modelBuilder.ApplyConfiguration(new GpsDeviceLocationPrivacyConfiguration());
			// Here, not in GpsDeviceMapStateConfiguration: only this context owns the table and its constraints.
			modelBuilder.Entity<GpsDeviceMapState>()
				.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			// The company map context reads the states changed since the cursor (companyMapContext_spec.md section 9).
			modelBuilder.Entity<GpsDeviceMapState>().HasIndex(e => e.LatestUpdate);
		}
	}
}
