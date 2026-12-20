namespace api_server.MapWeather
{
	public enum WeatherForecastOutcome
	{
		Done,
		/// <summary>No One Call key is configured (503, not remembered: the key may be set later).</summary>
		NotConfigured,
		/// <summary>The provider refused the key: the account has no One Call subscription (503 ForecastNotSubscribed).</summary>
		NotSubscribed,
		/// <summary>The provider failed, timed out or sent something unreadable (502).</summary>
		ProviderFailed,
	}

	public sealed record WeatherForecastLookup(WeatherForecastOutcome Outcome, MapWeatherForecastDto? Value = null);

	/// <summary>
	/// The forecast per place, rounded to <see cref="MapWeatherOptions.ForecastRoundDegrees"/> (0.05 degrees, about 5 km): every request for the same rounded place within
	/// <see cref="MapWeatherOptions.ForecastCacheMinutes"/> (10) shares one provider call, also while it is still running (single flight). A failure is remembered for
	/// <see cref="MapWeatherOptions.FailureMemorySeconds"/> (60) so a refused key or a provider outage is not asked again by every user. There is no daily limit in version 1.
	/// </summary>
	public sealed class WeatherForecastCache
	{
		/// <summary>When the dictionary has this many places, expired ones are dropped on the next insert.</summary>
		private const int SweepAt = 512;

		public WeatherForecastCache(IWeatherForecastSource source, MapWeatherOptions options, TimeProvider clock, ILogger<WeatherForecastCache> logger)
		{
			mSource = source;
			mOptions = options;
			mClock = clock;
			mLogger = logger;
		}

		/// <summary>The latitude or longitude rounded to the cache grid (the place the provider is asked about).</summary>
		public double Round(double degrees)
		{
			var step = mOptions.ForecastRoundDegrees;
			return Math.Round(Math.Round(degrees / step) * step, 4);
		}

		public async Task<WeatherForecastLookup> GetAsync(double latitude, double longitude, CancellationToken cancellationToken)
		{
			if (mOptions.ResolveOneCallApiKey() == null) return new(WeatherForecastOutcome.NotConfigured);

			var lat = Round(latitude);
			var lon = Round(longitude);
			var key = $"{lat:0.####}/{lon:0.####}";
			var now = mClock.GetUtcNow();
			Entry entry;
			var start = false;
			lock (mLock)
			{
				if (!mEntries.TryGetValue(key, out entry!) || entry.IsExpired(now))
				{
					if (mEntries.Count >= SweepAt)
					{
						foreach (var pair in mEntries.Where(p => p.Value.IsExpired(now)).ToList()) mEntries.Remove(pair.Key);
					}
					entry = new Entry();
					mEntries[key] = entry;
					start = true;
				}
			}
			// The load is shared by everyone waiting for it, so no caller's cancellation applies to it (the source has its own time-out).
			if (start) _ = Task.Run(() => loadAsync(entry, lat, lon));
			return await entry.Completion.Task.WaitAsync(cancellationToken);
		}

		private async Task loadAsync(Entry entry, double lat, double lon)
		{
			WeatherForecastLookup result;
			TimeSpan keep;
			try
			{
				var forecast = await mSource.GetForecastAsync(lat, lon, CancellationToken.None);
				result = new(WeatherForecastOutcome.Done, forecast);
				keep = TimeSpan.FromMinutes(Math.Max(1, mOptions.ForecastCacheMinutes));
			}
			catch (WeatherForecastNotSubscribedException)
			{
				result = new(WeatherForecastOutcome.NotSubscribed);
				keep = TimeSpan.FromSeconds(Math.Max(1, mOptions.FailureMemorySeconds));
			}
			catch (WeatherUpstreamException ex) when (ex.IsNotConfigured)
			{
				result = new(WeatherForecastOutcome.NotConfigured);
				keep = TimeSpan.Zero;
			}
			catch (Exception ex)
			{
				// Only our own exceptions carry a message written to be safe; for any other the type is enough.
				mLogger.LogWarning("Weather forecast for {Latitude:0.##}, {Longitude:0.##} failed: {Error}", lat, lon, ex is WeatherUpstreamException ? ex.Message : ex.GetType().Name);
				result = new(WeatherForecastOutcome.ProviderFailed);
				keep = TimeSpan.FromSeconds(Math.Max(1, mOptions.FailureMemorySeconds));
			}
			lock (mLock) entry.ExpiresAt = mClock.GetUtcNow() + keep;
			entry.Completion.SetResult(result);
		}

		private sealed class Entry
		{
			public TaskCompletionSource<WeatherForecastLookup> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			/// <summary>Null while the call is running.</summary>
			public DateTimeOffset? ExpiresAt { get; set; }
			public bool IsExpired(DateTimeOffset now) => ExpiresAt is { } at && now >= at;
		}

		private readonly IWeatherForecastSource mSource;
		private readonly MapWeatherOptions mOptions;
		private readonly TimeProvider mClock;
		private readonly ILogger mLogger;
		private readonly object mLock = new();
		private readonly Dictionary<string, Entry> mEntries = new();
	}
}
