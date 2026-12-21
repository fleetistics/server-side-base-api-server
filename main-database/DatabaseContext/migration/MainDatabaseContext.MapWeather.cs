using Microsoft.EntityFrameworkCore;

using db_model.Companies;
using db_model.MapWeather;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		// Saved places of the Weather Pro view (companyMapWeatherPlaces_plan.md). Table prefix: map_weather.
		private void createMapWeatherModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<MapWeatherPlace>(entity =>
			{
				entity.ToTable("map_weather_place");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Name).HasMaxLength(MapWeatherPlaceLimits.MaxNameLength);
				if (Database.IsNpgsql())
				{
					// The name is unique per person and company ignoring case: the column itself compares case-insensitively, so a plain index and == do it.
					entity.Property(e => e.Name).UseCollation(CaseInsensitiveCollation);
				}
				// One name once per user in one company. Also the lookup of the user's own list (UserId, CompanyId first).
				entity.HasIndex(e => new { e.UserId, e.CompanyId, e.Name }).IsUnique().HasDatabaseName("UX_map_weather_place_user_company_name");
				// FK index of the company side (a company delete cascades to its places).
				entity.HasIndex(e => e.CompanyId);
				// A place means nothing without its owner or the company it was saved in.
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Cascade);
			});
		}
	}
}
