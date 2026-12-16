using System.Globalization;

namespace api_server.MapWeather
{
	public enum WeatherRadarOutcome
	{
		Done,
		/// <summary>No published frame was found (latest only).</summary>
		NoFrame,
		/// <summary>time, z, x or y is not a whole number.</summary>
		NotNumbers,
		/// <summary>The time is not a multiple of 600 (unix seconds).</summary>
		BadStep,
		/// <summary>The time is in the future or more than 2 hours back.</summary>
		BadAge,
		/// <summary>z is outside 0 to 12.</summary>
		BadZoom,
		/// <summary>x or y is outside the tile grid of z.</summary>
		BadTile,
		/// <summary>The provider failed or timed out.</summary>
		ProviderFailed,
		/// <summary>The provider's key is not configured.</summary>
		NotConfigured,
	}

	public sealed record WeatherRadarResult<T>(WeatherRadarOutcome Outcome, T? Value = default)
	{
		public static WeatherRadarResult<T> Ok(T value) => new(WeatherRadarOutcome.Done, value);
		public static WeatherRadarResult<T> Fail(WeatherRadarOutcome outcome) => new(outcome);
	}

	public interface IWeatherRadarService
	{
		/// <summary>The newest published frame (unix seconds, a multiple of 600) that is not older than 2 hours; <see cref="WeatherRadarOutcome.NoFrame"/> when there is none.</summary>
		Task<WeatherRadarResult<long>> GetLatestAsync(CancellationToken cancellationToken);

		/// <summary>
		/// The PNG tile of a frame. The values arrive as text so a bad one is a validation outcome with a short message, not a routing miss.
		/// A picture the provider does not have is not an error: that part of the tile is transparent.
		/// </summary>
		Task<WeatherRadarResult<byte[]>> GetTileAsync(string time, string z, string x, string y, CancellationToken cancellationToken);
	}

	/// <summary>The rules of the radar endpoints (MF5's WeatherRadarController, without the HTTP) in front of any <see cref="IWeatherTileSource"/>.</summary>
	public sealed class WeatherRadarService : IWeatherRadarService
	{
		/// <summary>Frames older than this are not served (and are not reported as the latest): the radar is only of use while it is fresh.</summary>
		public const int MaxFrameAgeSeconds = 2 * 3600;

		public WeatherRadarService(IWeatherTileSource tiles, TimeProvider clock, ILogger<WeatherRadarService> logger)
		{
			mTiles = tiles;
			mClock = clock;
			mLogger = logger;
		}

		public async Task<WeatherRadarResult<long>> GetLatestAsync(CancellationToken cancellationToken)
		{
			try
			{
				var time = await mTiles.GetLatestFrameAsync(cancellationToken);
				if (time == null || time < mClock.GetUtcNow().ToUnixTimeSeconds() - MaxFrameAgeSeconds)
				{
					return WeatherRadarResult<long>.Fail(WeatherRadarOutcome.NoFrame);
				}
				return WeatherRadarResult<long>.Ok(time.Value);
			}
			catch (WeatherUpstreamException ex)
			{
				mLogger.LogWarning("Weather radar: latest frame failed: {Error}", ex.Message);
				return WeatherRadarResult<long>.Fail(ex.IsNotConfigured ? WeatherRadarOutcome.NotConfigured : WeatherRadarOutcome.ProviderFailed);
			}
		}

		public async Task<WeatherRadarResult<byte[]>> GetTileAsync(string time, string z, string x, string y, CancellationToken cancellationToken)
		{
			if (!long.TryParse(time, NumberStyles.None, CultureInfo.InvariantCulture, out var frame) || !int.TryParse(z, NumberStyles.None, CultureInfo.InvariantCulture, out var zoom)
				|| !int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var column) || !int.TryParse(y, NumberStyles.None, CultureInfo.InvariantCulture, out var row))
			{
				return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.NotNumbers);
			}
			if (frame % RadarGeometry.FrameStepSeconds != 0) return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.BadStep);
			var now = mClock.GetUtcNow().ToUnixTimeSeconds();
			if (frame > now || frame < now - MaxFrameAgeSeconds) return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.BadAge);
			if (zoom > RadarGeometry.MaxZoom) return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.BadZoom);
			if (column >= 1 << zoom || row >= 1 << zoom) return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.BadTile);

			try
			{
				return WeatherRadarResult<byte[]>.Ok(await mTiles.RenderTileAsync(frame, zoom, column, row, cancellationToken));
			}
			catch (WeatherUpstreamException ex)
			{
				mLogger.LogWarning("Weather radar: tile {Time}/{Z}/{X}/{Y} failed: {Error}", frame, zoom, column, row, ex.Message);
				return WeatherRadarResult<byte[]>.Fail(ex.IsNotConfigured ? WeatherRadarOutcome.NotConfigured : WeatherRadarOutcome.ProviderFailed);
			}
		}

		private readonly IWeatherTileSource mTiles;
		private readonly TimeProvider mClock;
		private readonly ILogger mLogger;
	}
}
