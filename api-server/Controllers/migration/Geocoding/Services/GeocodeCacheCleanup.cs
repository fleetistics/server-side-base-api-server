using db_model.Geocoding;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.EntityFrameworkCore;

namespace api_server.Geocoding
{
	/// <summary>How many rows one cleanup run deleted.</summary>
	public sealed record GeocodeCacheCleanupResult(int Reverse, int Search);

	/// <summary>
	/// Deletes expired geocoder cache rows (geocoding_spec.md section 6.1), once at startup and then daily; modelled on <c>MfaCleanupService</c>: the singleton makes
	/// a scope per run. Rows are deleted with <c>ExecuteDelete</c>, by the index on <c>ExpirationDate</c>. A failed run logs and tries again the next day.
	/// </summary>
	public sealed class GeocodeCacheCleanup(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<GeocodeCacheCleanup> logger) : BackgroundService
	{
		private static readonly TimeSpan RunInterval = TimeSpan.FromHours(24);

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				try
				{
					using var scope = scopeFactory.CreateScope();
					var db = scope.ServiceProvider.GetRequiredService<MainDatabaseContext>();
					var result = await RunOnceAsync(db, time.GetUtcNow().UtcDateTime, stoppingToken);
					if (result.Reverse + result.Search > 0)
					{
						logger.LogInformation("Geocoder cache cleanup: deleted {Reverse} reverse and {Search} search entries", result.Reverse, result.Search);
					}
				}
				catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
				{
					return;
				}
				catch (Exception ex)
				{
					logger.LogError(ex, "Geocoder cache cleanup run failed");
				}

				await Task.Delay(RunInterval, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
			}
		}

		/// <summary>One cleanup pass at <paramref name="now"/> (public so a test can run it without waiting a day).</summary>
		public static async Task<GeocodeCacheCleanupResult> RunOnceAsync(DbContext db, DateTime now, CancellationToken cancellationToken)
		{
			var reverse = await db.Set<GeocodeReverseCache>().Where(e => e.ExpirationDate < now).ExecuteDeleteAsync(cancellationToken);
			var search = await db.Set<GeocodeSearchCache>().Where(e => e.ExpirationDate < now).ExecuteDeleteAsync(cancellationToken);
			return new GeocodeCacheCleanupResult(reverse, search);
		}
	}
}
