using Microsoft.EntityFrameworkCore;
using db_model.Geocoding;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	/// <summary>
	/// The geocoder's durable cache (geocoding_spec.md section 6): two tables with the prefix <c>geocode_</c>. They hold no company data (the keys are a grid
	/// cell and a hash), so there is no CompanyId. The writer is the geocoder's store, with raw upserts (ON CONFLICT ... DO UPDATE) so that two requests for
	/// the same key do not fail, and the daily <c>GeocodeCacheCleanup</c>, which deletes by <c>ExpirationDate</c>.
	/// </summary>
	public partial class MainDatabaseContext
	{
		private void createGeocodingModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<GeocodeReverseCache>(entity =>
			{
				entity.ToTable("geocode_reverse_cache");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Language).HasMaxLength(GeocodingLimits.Language);
				entity.Property(e => e.Provider).HasMaxLength(GeocodingLimits.Provider);
				// jsonb: the shape is ours and versioned ("v"), and nothing ever filters or joins on it.
				entity.Property(e => e.Result).HasColumnType("jsonb");
				// The upsert and the lookup go through this key.
				entity.HasIndex(e => new { e.CellLat, e.CellLon, e.Language }).IsUnique().HasDatabaseName("UX_geocode_reverse_cache_cell");
				// The cleanup deletes by age.
				entity.HasIndex(e => e.ExpirationDate);
			});

			modelBuilder.Entity<GeocodeSearchCache>(entity =>
			{
				entity.ToTable("geocode_search_cache");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.QueryKey).HasMaxLength(GeocodingLimits.QueryKey);
				entity.Property(e => e.Language).HasMaxLength(GeocodingLimits.Language);
				entity.Property(e => e.Provider).HasMaxLength(GeocodingLimits.Provider);
				entity.Property(e => e.Result).HasColumnType("jsonb");
				entity.HasIndex(e => e.QueryKey).IsUnique().HasDatabaseName("UX_geocode_search_cache_key");
				entity.HasIndex(e => e.ExpirationDate);
			});
		}
	}
}
