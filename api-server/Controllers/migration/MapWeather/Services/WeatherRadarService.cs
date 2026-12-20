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
		/// <summary>The time is more than 2 hours back.</summary>
		BadAge,
		/// <summary>The time is after the newest observed frame and after the newest forecast frame (or there is no forecast): 404.</summary>
		OutsideWindow,
		/// <summary>z is outside 0 to 12.</summary>
		BadZoom,
		/// <summary>x or y is outside the tile grid of z.</summary>
		BadTile,
		/// <summary>The provider failed or timed out.</summary>
		ProviderFailed,
		/// <summary>The provider's key is not configured.</summary>
		NotConfigured,
	}

	/// <summary>The radar timeline (GET /api/map-weather/radar/frames): the observed frames up to <see cref="LatestObserved"/>, then the model's frames from <see cref="ForecastFrom"/> to <see cref="ForecastUntil"/> (both null when there is no forecast).</summary>
	public sealed record RadarFrames(long LatestObserved, long? ForecastFrom, long? ForecastUntil);

	public sealed record WeatherRadarResult<T>(WeatherRadarOutcome Outcome, T? Value = default)
	{
		/// <summary>For a tile: it came from the forecast model, so it changes with the next model run and must not be cached as immutable.</summary>
		public bool IsForecast { get; init; }
		public static WeatherRadarResult<T> Ok(T value) => new(WeatherRadarOutcome.Done, value);
		public static WeatherRadarResult<T> Fail(WeatherRadarOutcome outcome) => new(outcome);
	}

	public interface IWeatherRadarService
	{
		/// <summary>The newest published frame (unix seconds, a multiple of 600) that is not older than 2 hours; <see cref="WeatherRadarOutcome.NoFrame"/> when there is none.</summary>
		Task<WeatherRadarResult<long>> GetLatestAsync(CancellationToken cancellationToken);

		/// <summary>The observed latest frame and the forecast window (the forecast edge is looked for from now forward and kept for 5 minutes). <see cref="WeatherRadarOutcome.NoFrame"/> when no observed frame is published; a forecast that cannot be found just leaves its two times null.</summary>
		Task<WeatherRadarResult<RadarFrames>> GetFramesAsync(CancellationToken cancellationToken);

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

		public async Task<WeatherRadarResult<RadarFrames>> GetFramesAsync(CancellationToken cancellationToken)
		{
			var latest = await GetLatestAsync(cancellationToken);
			if (latest.Outcome != WeatherRadarOutcome.Done) return WeatherRadarResult<RadarFrames>.Fail(latest.Outcome);
			long? edge = null;
			try
			{
				edge = await mTiles.GetForecastEdgeAsync(cancellationToken);
			}
			catch (WeatherUpstreamException ex)
			{
				// The observed radar still works without the forecast.
				mLogger.LogWarning("Weather radar: forecast edge failed: {Error}", ex.Message);
			}
			var from = latest.Value + RadarGeometry.FrameStepSeconds;
			return WeatherRadarResult<RadarFrames>.Ok(edge is { } until && until >= from
				? new RadarFrames(latest.Value, from, until)
				: new RadarFrames(latest.Value, null, null));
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
			if (frame < now - MaxFrameAgeSeconds) return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.BadAge);
			if (zoom > RadarGeometry.MaxZoom) return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.BadZoom);
			if (column >= 1 << zoom || row >= 1 << zoom) return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.BadTile);

			try
			{
				// Up to the newest observed frame the tile is observed (while none is known yet, up to now: as before the forecast existed); after it, the model's, up to its edge.
				var latest = await mTiles.GetLatestFrameAsync(cancellationToken);
				var observedUntil = latest ?? now / RadarGeometry.FrameStepSeconds * RadarGeometry.FrameStepSeconds;
				var forecast = frame > observedUntil;
				if (forecast)
				{
					var edge = await mTiles.GetForecastEdgeAsync(cancellationToken);
					if (edge == null || frame > edge) return WeatherRadarResult<byte[]>.Fail(WeatherRadarOutcome.OutsideWindow);
				}
				var png = await mTiles.RenderTileAsync(forecast ? RadarGeometry.ForecastModel : RadarGeometry.NowcastModel, frame, zoom, column, row, cancellationToken);
				return new WeatherRadarResult<byte[]>(WeatherRadarOutcome.Done, png) { IsForecast = forecast };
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
