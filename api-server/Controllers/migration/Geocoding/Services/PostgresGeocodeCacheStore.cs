using db_model.Geocoding;
using exs.Geocoding;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.EntityFrameworkCore;

namespace api_server.Geocoding
{
	/// <summary>
	/// The durable geocoder cache on PostgreSQL (geocoding_spec.md section 6): <c>geocode_reverse_cache</c> and <c>geocode_search_cache</c>. The geocoder is a singleton
	/// and calls this from any thread, so every call makes its own scope and context (the pattern of <c>MfaCleanupService</c>), and it uses the context directly:
	/// the write is one raw <c>INSERT ... ON CONFLICT ... DO UPDATE</c>, which the repository does not offer, and two users asking for the same new key at the
	/// same moment must both succeed. It does not check <see cref="GeocodeCacheEntry.ExpiresUtc"/>: the geocoder does, and the daily cleanup deletes the rows.
	/// An exception here costs the geocoder a cache miss, never an answer.
	/// </summary>
	public sealed class PostgresGeocodeCacheStore : IGeocodeCacheStore
	{
		private readonly IServiceScopeFactory mScopeFactory;

		public PostgresGeocodeCacheStore(IServiceScopeFactory scopeFactory)
		{
			mScopeFactory = scopeFactory;
		}

		public async Task<GeocodeCacheEntry?> GetReverseAsync(int cellLat, int cellLon, string language, CancellationToken cancellationToken)
		{
			using var scope = mScopeFactory.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<MainDatabaseContext>();
			var row = await db.Set<GeocodeReverseCache>().AsNoTracking()
				.Where(e => e.CellLat == cellLat && e.CellLon == cellLon && e.Language == language)
				.Select(e => new { e.Result, e.Provider, e.CreationDate, e.ExpirationDate })
				.FirstOrDefaultAsync(cancellationToken);
			return row == null ? null : new GeocodeCacheEntry(row.Result, row.Provider, Utc(row.CreationDate), Utc(row.ExpirationDate));
		}

		public async Task SetReverseAsync(int cellLat, int cellLon, string language, GeocodeCacheEntry entry, CancellationToken cancellationToken)
		{
			using var scope = mScopeFactory.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<MainDatabaseContext>();
			var created = Utc(entry.CreatedUtc);
			var expires = Utc(entry.ExpiresUtc);
			// Column names are quoted PascalCase (db-structure.md 4.5). The jsonb cast: the parameter is text, a NotFound answer is a SQL null.
			await db.Database.ExecuteSqlInterpolatedAsync($"""
				INSERT INTO geocode_reverse_cache ("CellLat", "CellLon", "Language", "Result", "Provider", "CreationDate", "ExpirationDate")
				VALUES ({cellLat}, {cellLon}, {language}, {entry.ResultJson}::jsonb, {entry.Provider}, {created}, {expires})
				ON CONFLICT ("CellLat", "CellLon", "Language") DO UPDATE SET
					"Result" = EXCLUDED."Result", "Provider" = EXCLUDED."Provider",
					"CreationDate" = EXCLUDED."CreationDate", "ExpirationDate" = EXCLUDED."ExpirationDate"
				""", cancellationToken);
		}

		public async Task<GeocodeCacheEntry?> GetSearchAsync(string queryKey, CancellationToken cancellationToken)
		{
			using var scope = mScopeFactory.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<MainDatabaseContext>();
			var row = await db.Set<GeocodeSearchCache>().AsNoTracking()
				.Where(e => e.QueryKey == queryKey)
				.Select(e => new { e.Result, e.Provider, e.CreationDate, e.ExpirationDate })
				.FirstOrDefaultAsync(cancellationToken);
			return row == null ? null : new GeocodeCacheEntry(row.Result, row.Provider, Utc(row.CreationDate), Utc(row.ExpirationDate));
		}

		public async Task SetSearchAsync(string queryKey, string language, GeocodeCacheEntry entry, CancellationToken cancellationToken)
		{
			using var scope = mScopeFactory.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<MainDatabaseContext>();
			var created = Utc(entry.CreatedUtc);
			var expires = Utc(entry.ExpiresUtc);
			await db.Database.ExecuteSqlInterpolatedAsync($"""
				INSERT INTO geocode_search_cache ("QueryKey", "Language", "Result", "Provider", "CreationDate", "ExpirationDate")
				VALUES ({queryKey}, {language}, {entry.ResultJson}::jsonb, {entry.Provider}, {created}, {expires})
				ON CONFLICT ("QueryKey") DO UPDATE SET
					"Language" = EXCLUDED."Language", "Result" = EXCLUDED."Result", "Provider" = EXCLUDED."Provider",
					"CreationDate" = EXCLUDED."CreationDate", "ExpirationDate" = EXCLUDED."ExpirationDate"
				""", cancellationToken);
		}

		/// <summary>timestamptz values go in and come out as UTC; a value of unspecified kind is taken as UTC (the library only uses UTC).</summary>
		private static DateTime Utc(DateTime value) => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
	}
}
