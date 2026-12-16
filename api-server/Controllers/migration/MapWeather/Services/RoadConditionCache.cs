namespace api_server.MapWeather
{
	/// <summary>A device and the position to ask the road state at.</summary>
	public sealed record RoadDevicePosition(int DeviceId, double Latitude, double Longitude);

	/// <summary>A device's road state with the position and time it was asked at.</summary>
	public sealed record RoadDeviceReading(int DeviceId, double Latitude, double Longitude, RoadReading Reading);

	/// <summary>
	/// The per-device cache and the batching in front of an <see cref="IRoadConditionSource"/> (companyMapWeather_spec.md section 4.5). It knows devices and positions only, never companies,
	/// so what it may be asked about is decided by the caller (<see cref="RoadConditionService"/>: visible devices of the caller's company).
	/// <list type="bullet">
	/// <item>An entry holds the position asked about, the time and the answer. A device is asked again only when its entry is older than <c>RoadRefreshMinutes</c> or it has moved more than <c>RoadMoveKm</c> from the position asked about.</item>
	/// <item>The devices due are sent in batches of <c>RoadBatchSize</c> points, at most <c>UpstreamConcurrency</c> batches at once, <c>dt</c> = now. A device already being asked by another request is not asked twice.</item>
	/// <item>A batch that fails leaves its devices out of the answer (a previous entry is still used up to twice <c>RoadRefreshMinutes</c>, if the device has not moved too far), is logged once a minute, and is not retried for a minute.</item>
	/// <item>The answer waits at most <c>RoadAnswerSeconds</c>; batches still running finish in the background and fill the cache for the next poll.</item>
	/// <item>Entries of devices not seen for a day are dropped.</item>
	/// </list>
	/// </summary>
	public sealed class RoadConditionCache
	{
		public static readonly TimeSpan FailureRetryDelay = TimeSpan.FromSeconds(60);
		public static readonly TimeSpan ForgetAfter = TimeSpan.FromDays(1);
		public static readonly TimeSpan FailureLogInterval = TimeSpan.FromMinutes(1);

		public RoadConditionCache(IRoadConditionSource source, MapWeatherOptions options, TimeProvider clock, ILogger<RoadConditionCache> logger)
		{
			mSource = source;
			mOptions = options;
			mClock = clock;
			mLogger = logger;
			mUpstream = new SemaphoreSlim(Math.Max(1, options.UpstreamConcurrency));
		}

		/// <summary>The readings of the devices that have a usable one, in the order of <paramref name="devices"/>. Never throws for a provider problem.</summary>
		public async Task<IReadOnlyList<RoadDeviceReading>> GetAsync(IReadOnlyList<RoadDevicePosition> devices, CancellationToken cancellationToken)
		{
			var now = mClock.GetUtcNow();
			var refresh = TimeSpan.FromMinutes(Math.Max(1, mOptions.RoadRefreshMinutes));
			var waits = new List<Task>();
			lock (mLock)
			{
				prune(now);
				var due = new List<RoadDevicePosition>();
				foreach (var device in devices)
				{
					mEntries.TryGetValue(device.DeviceId, out var entry);
					if (entry != null) entry.LastSeen = now;
					// A device whose last batch failed is not asked again for a minute.
					var isDue = !(mFailedUntil.TryGetValue(device.DeviceId, out var failedUntil) && failedUntil > now)
						&& (entry == null
							|| now - entry.AskedAt > refresh
							|| kilometres(entry.Latitude, entry.Longitude, device.Latitude, device.Longitude) > mOptions.RoadMoveKm);
					if (!isDue) continue;
					if (mInFlight.TryGetValue(device.DeviceId, out var running)) waits.Add(running);
					else due.Add(device);
				}
				foreach (var batch in due.Chunk(Math.Max(1, mOptions.RoadBatchSize)))
				{
					var points = batch;
					var task = Task.Run(() => runBatchAsync(points, now));
					foreach (var device in points) mInFlight[device.DeviceId] = task;
					waits.Add(task);
				}
			}

			if (waits.Count > 0)
			{
				var all = Task.WhenAll(waits);
				// Past the answer time the batches go on in the background; the caller gives up waiting, not the work.
				using var stopWaiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				var deadline = Task.Delay(TimeSpan.FromSeconds(Math.Max(1, mOptions.RoadAnswerSeconds)), stopWaiting.Token);
				await Task.WhenAny(all, deadline);
				stopWaiting.Cancel();
				cancellationToken.ThrowIfCancellationRequested();
			}

			var result = new List<RoadDeviceReading>();
			now = mClock.GetUtcNow();
			lock (mLock)
			{
				foreach (var device in devices)
				{
					if (!mEntries.TryGetValue(device.DeviceId, out var entry) || entry.Reading == null) continue;
					// A previous entry is used up to twice the refresh time, and only while the device is still near the place it was asked about.
					if (now - entry.AskedAt > refresh * 2) continue;
					if (kilometres(entry.Latitude, entry.Longitude, device.Latitude, device.Longitude) > mOptions.RoadMoveKm) continue;
					result.Add(new RoadDeviceReading(device.DeviceId, entry.Latitude, entry.Longitude, entry.Reading));
				}
			}
			return result;
		}

		private async Task runBatchAsync(RoadDevicePosition[] batch, DateTimeOffset askedAt)
		{
			try
			{
				IReadOnlyList<RoadReading>? readings = null;
				Exception? failure = null;
				await mUpstream.WaitAsync();
				try
				{
					var time = askedAt.ToUnixTimeSeconds();
					readings = await mSource.GetAsync(batch.Select(d => new RoadPoint(d.DeviceId, d.Latitude, d.Longitude, time)).ToList(), CancellationToken.None);
				}
				catch (Exception ex)
				{
					failure = ex;
				}
				finally
				{
					mUpstream.Release();
				}

				lock (mLock)
				{
					var finished = mClock.GetUtcNow();
					if (failure != null)
					{
						// Keep the previous reading (if any) but do not retry at once.
						foreach (var device in batch) mFailedUntil[device.DeviceId] = finished + FailureRetryDelay;
						logFailure(failure, finished);
					}
					else
					{
						foreach (var device in batch) mFailedUntil.Remove(device.DeviceId);
						var byDevice = readings!.GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.First());
						// A device the provider gave no answer for is remembered as "no answer" so that it is not asked again at every poll.
						foreach (var device in batch)
						{
							byDevice.TryGetValue(device.DeviceId, out var reading);
							mEntries[device.DeviceId] = new Entry(device.Latitude, device.Longitude, askedAt, reading, finished);
						}
					}
				}
			}
			finally
			{
				lock (mLock)
				{
					foreach (var device in batch)
					{
						// Only this batch can have registered these devices: a device already in flight is never put in another batch.
						mInFlight.Remove(device.DeviceId);
					}
				}
			}
		}

		// call under mLock
		private void logFailure(Exception failure, DateTimeOffset now)
		{
			if (now - mLastFailureLog < FailureLogInterval) return;
			mLastFailureLog = now;
			// Our own exceptions carry a message written to be safe; for any other the type is enough (an exception text can carry the request URL, and so the key).
			mLogger.LogWarning("Road conditions: a batch failed: {Error}", failure is WeatherUpstreamException ? failure.Message : failure.GetType().Name);
		}

		// call under mLock
		private void prune(DateTimeOffset now)
		{
			if (now - mLastPrune < TimeSpan.FromMinutes(10)) return;
			mLastPrune = now;
			foreach (var (id, entry) in mEntries.ToList())
			{
				if (now - entry.LastSeen > ForgetAfter) mEntries.Remove(id);
			}
			foreach (var (id, until) in mFailedUntil.ToList())
			{
				if (until <= now) mFailedUntil.Remove(id);
			}
		}

		/// <summary>The number of devices remembered (for tests).</summary>
		public int EntryCount { get { lock (mLock) return mEntries.Count; } }

		/// <summary>Great-circle distance in kilometres (haversine).</summary>
		public static double kilometres(double lat1, double lon1, double lat2, double lon2)
		{
			const double R = 6371.0088;
			var dLat = (lat2 - lat1) * Math.PI / 180;
			var dLon = (lon2 - lon1) * Math.PI / 180;
			var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
				+ Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
			return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
		}

		private sealed class Entry(double latitude, double longitude, DateTimeOffset askedAt, RoadReading? reading, DateTimeOffset lastSeen)
		{
			public double Latitude { get; } = latitude;
			public double Longitude { get; } = longitude;
			public DateTimeOffset AskedAt { get; } = askedAt;
			/// <summary>Null when the provider gave no answer for the point.</summary>
			public RoadReading? Reading { get; } = reading;
			public DateTimeOffset LastSeen { get; set; } = lastSeen;
		}

		private readonly IRoadConditionSource mSource;
		private readonly MapWeatherOptions mOptions;
		private readonly TimeProvider mClock;
		private readonly ILogger mLogger;
		private readonly SemaphoreSlim mUpstream;
		private readonly object mLock = new();
		private readonly Dictionary<int, Entry> mEntries = new();
		private readonly Dictionary<int, Task> mInFlight = new();
		private readonly Dictionary<int, DateTimeOffset> mFailedUntil = new();
		private DateTimeOffset mLastFailureLog = DateTimeOffset.MinValue;
		private DateTimeOffset mLastPrune = DateTimeOffset.MinValue;
	}
}
