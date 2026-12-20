using Microsoft.Extensions.Caching.Memory;
using SkiaSharp;

namespace api_server.MapWeather
{
	/// <summary>
	/// XYZ PNG tiles of the OpenWeather nowcast radar. Decoded pictures are kept in a small LRU (a missing picture is remembered for a minute), rendered tiles in a size-limited memory cache,
	/// and concurrent requests for the same picture or tile share one piece of work. Downloads are limited by <see cref="MapWeatherOptions.UpstreamConcurrency"/>.
	/// </summary>
	public sealed class OpenWeatherRadarTileSource : IWeatherTileSource, IDisposable
	{
		private const int MaxFrameLookBackSteps = 18;	   // the newest nowcast frame is often not published yet: look back up to 3 hours
		private static readonly TimeSpan sMissingPictureMemory = TimeSpan.FromSeconds(60);
		private static readonly TimeSpan sLatestFrameMemory = TimeSpan.FromSeconds(60);
		private static readonly TimeSpan sForecastEdgeMemory = TimeSpan.FromMinutes(5);
		private const int MaxForecastSteps = 144;	// never look further than 24 hours ahead (the edge is about 6 hours)
		private const long TileCacheBytes = 64L * 1024 * 1024;

		private static readonly Lazy<byte[]> sTransparentTile = new(() => encodePng(new byte[RadarGeometry.TileSize * RadarGeometry.TileSize * 4]));

		public OpenWeatherRadarTileSource(IRadarPictureSource source, MapWeatherOptions options, TimeProvider timeProvider, ILogger<OpenWeatherRadarTileSource> logger)
		{
			mSource = source;
			mTime = timeProvider;
			mLogger = logger;
			mMaxPictures = Math.Max(1, options.RadarMaxCachedPictures);
			mTileMinutes = Math.Max(1, options.RadarTileCacheMinutes);
			mUpstream = new SemaphoreSlim(Math.Max(1, options.UpstreamConcurrency));
			mTiles = new MemoryCache(new MemoryCacheOptions { SizeLimit = TileCacheBytes });
		}

		/// <summary>A fully transparent tile (shared, do not change it).</summary>
		public static byte[] TransparentTile => sTransparentTile.Value;

		// ── The newest published frame ───────────────────────────────────────────────────────────

		/// <summary>
		/// The newest frame (unix seconds, a multiple of 600) whose level-0 picture exists: starts at the current 10 minutes and looks back up to 18 steps. Null when there is none.
		/// The answer is kept for a minute; a failure of the upstream is thrown and not kept.
		/// </summary>
		public Task<long?> GetLatestFrameAsync(CancellationToken cancellationToken)
		{
			Task<long?> task;
			lock (mLatestLock)
			{
				var stale = mLatestTask is { IsCompleted: true } && (mLatestTask.IsFaulted || mLatestTask.IsCanceled || mTime.GetUtcNow() >= mLatestExpires);
				if (mLatestTask == null || stale)
				{
					var started = Task.Run(findLatestFrameAsync);
					mLatestTask = started;
				}
				task = mLatestTask;
			}
			return task.WaitAsync(cancellationToken);
		}

		private async Task<long?> findLatestFrameAsync()
		{
			var start = mTime.GetUtcNow().ToUnixTimeSeconds() / RadarGeometry.FrameStepSeconds * RadarGeometry.FrameStepSeconds;
			long? found = null;
			for (var step = 0; step <= MaxFrameLookBackSteps && found == null; step++)
			{
				var frame = start - step * (long)RadarGeometry.FrameStepSeconds;
				if (await getPictureAsync(RadarGeometry.NowcastModel, frame, 0, 0, 0, CancellationToken.None) != null) found = frame;
			}
			lock (mLatestLock) mLatestExpires = mTime.GetUtcNow() + sLatestFrameMemory;
			return found;
		}

		/// <summary>
		/// The newest forecast frame that exists, found from the current 10 minutes forward: doubling steps (1 h, 2 h, 4 h ...) until a frame is missing, then a binary search inside that gap
		/// (the frames from now up to the edge all exist). Null when not even the current frame exists. Kept for 5 minutes and shared by concurrent callers; a failure is thrown, not kept.
		/// </summary>
		public Task<long?> GetForecastEdgeAsync(CancellationToken cancellationToken)
		{
			Task<long?> task;
			lock (mEdgeLock)
			{
				var stale = mEdgeTask is { IsCompleted: true } && (mEdgeTask.IsFaulted || mEdgeTask.IsCanceled || mTime.GetUtcNow() >= mEdgeExpires);
				if (mEdgeTask == null || stale)
				{
					mEdgeTask = Task.Run(findForecastEdgeAsync);
				}
				task = mEdgeTask;
			}
			return task.WaitAsync(cancellationToken);
		}

		private async Task<long?> findForecastEdgeAsync()
		{
			var start = mTime.GetUtcNow().ToUnixTimeSeconds() / RadarGeometry.FrameStepSeconds * RadarGeometry.FrameStepSeconds;
			async Task<bool> exists(int steps) => await getPictureAsync(RadarGeometry.ForecastModel, start + steps * (long)RadarGeometry.FrameStepSeconds, 0, 0, 0, CancellationToken.None) != null;

			long? edge = null;
			if (await exists(0))
			{
				var lo = 0;
				int hi;
				for (var probe = 6; ; probe = Math.Min(probe * 2, MaxForecastSteps))
				{
					if (await exists(probe))
					{
						lo = probe;
						if (probe >= MaxForecastSteps) { hi = MaxForecastSteps + 1; break; }
					}
					else { hi = probe; break; }
				}
				while (hi - lo > 1)
				{
					var mid = (lo + hi) / 2;
					if (await exists(mid)) lo = mid; else hi = mid;
				}
				edge = start + lo * (long)RadarGeometry.FrameStepSeconds;
			}
			lock (mEdgeLock) mEdgeExpires = mTime.GetUtcNow() + sForecastEdgeMemory;
			return edge;
		}

		// ── Tiles ────────────────────────────────────────────────────────────────────────────────

		/// <summary>
		/// The PNG (256 x 256 RGBA) of the XYZ tile z/x/y of a frame. A picture that does not exist is not an error: that part of the tile is transparent (or comes from a coarser level).
		/// Throws when the upstream fails; that is not kept, so the next request tries again.
		/// </summary>
		public Task<byte[]> RenderTileAsync(long frameTime, int z, int x, int y, CancellationToken cancellationToken) =>
			RenderTileAsync(RadarGeometry.NowcastModel, frameTime, z, x, y, cancellationToken);

		/// <summary>The same for the model "nowcast" (observed) or "forecast".</summary>
		public Task<byte[]> RenderTileAsync(string model, long frameTime, int z, int x, int y, CancellationToken cancellationToken)
		{
			if (model != RadarGeometry.NowcastModel && model != RadarGeometry.ForecastModel) throw new ArgumentOutOfRangeException(nameof(model));
			if (z < 0 || z > RadarGeometry.MaxZoom) throw new ArgumentOutOfRangeException(nameof(z));
			if (x < 0 || x >= 1 << z) throw new ArgumentOutOfRangeException(nameof(x));
			if (y < 0 || y >= 1 << z) throw new ArgumentOutOfRangeException(nameof(y));
			var key = $"{model}/{frameTime}/{z}/{x}/{y}";
			if (mTiles.TryGetValue(key, out byte[]? cached) && cached != null) return Task.FromResult(cached);
			Task<byte[]> task;
			lock (mTileLock)
			{
				if (!mTilesInFlight.TryGetValue(key, out task!))
				{
					task = Task.Run(() => renderAndKeepAsync(key, model, frameTime, z, x, y));
					mTilesInFlight[key] = task;
				}
			}
			return task.WaitAsync(cancellationToken);
		}

		private async Task<byte[]> renderAndKeepAsync(string key, string model, long frameTime, int z, int x, int y)
		{
			try
			{
				var png = await renderAsync(model, frameTime, z, x, y);
				mTiles.Set(key, png, new MemoryCacheEntryOptions { Size = png.Length, AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(mTileMinutes) });
				return png;
			}
			finally
			{
				lock (mTileLock) mTilesInFlight.Remove(key);
			}
		}

		private async Task<byte[]> renderAsync(string model, long frameTime, int z, int x, int y)
		{
			var level = RadarGeometry.LevelForZoom(z);
			var set = new RadarPictureSet();
			// the pictures of the wanted level that the tile reads; where one is missing, the picture of the coarser level that covers it is fetched too
			var wanted = RadarGeometry.PicturesFor(level, z, x, y).ToHashSet();
			for (var lv = level; lv >= 0 && wanted.Count > 0; lv--)
			{
				var current = lv;
				var loaded = await Task.WhenAll(wanted.Select(async p => (p.Col, p.Row, Picture: await getPictureAsync(model, frameTime, current, p.Col, p.Row, CancellationToken.None))));
				var parents = new HashSet<(int Col, int Row)>();
				foreach (var (col, row, picture) in loaded)
				{
					if (picture != null) set.Set(current, col, row, picture);
					else if (current > 0) parents.Add((col / 4, row / 4));
				}
				wanted = parents;
			}
			var rgba = RadarTileRenderer.RenderRgba(set, z, x, y, out var anyVisible);
			return anyVisible ? encodePng(rgba) : TransparentTile;
		}

		private static byte[] encodePng(byte[] rgba)
		{
			using var image = SKImage.FromPixelCopy(new SKImageInfo(RadarGeometry.TileSize, RadarGeometry.TileSize, SKColorType.Rgba8888, SKAlphaType.Unpremul), rgba);
			using var data = image.Encode(SKEncodedImageFormat.Png, 100);
			return data.ToArray();
		}

		// ── Pictures ─────────────────────────────────────────────────────────────────────────────

		private sealed class PictureEntry
		{
			public PictureEntry(PictureKey key) { Key = key; }
			public PictureKey Key { get; }
			public TaskCompletionSource<RadarPicture?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public LinkedListNode<PictureKey>? Node { get; set; }
			/// <summary>Set when the load finished (in-flight entries are never evicted).</summary>
			public bool Done { get; set; }
			/// <summary>For a picture that does not exist: when to try again.</summary>
			public DateTimeOffset? RetryAt { get; set; }
		}

		private readonly record struct PictureKey(string Model, long FrameTime, int Level, int Col, int Row);

		private Task<RadarPicture?> getPictureAsync(string model, long frameTime, int level, int col, int row, CancellationToken cancellationToken)
		{
			var key = new PictureKey(model, frameTime, level, col, row);
			PictureEntry? entry;
			var start = false;
			lock (mPictureLock)
			{
				if (mPictures.TryGetValue(key, out entry) && entry.RetryAt is { } retryAt && mTime.GetUtcNow() >= retryAt)
				{
					removePicture(entry);
					entry = null;
				}
				if (entry == null)
				{
					entry = new PictureEntry(key);
					mPictures[key] = entry;
					entry.Node = mPictureOrder.AddFirst(key);
					start = true;
				}
				else if (entry.Node != null && entry.Node != mPictureOrder.First)
				{
					mPictureOrder.Remove(entry.Node);
					mPictureOrder.AddFirst(entry.Node);
				}
			}
			if (start)
			{
				var started = entry;
				_ = Task.Run(() => loadPictureAsync(started));
			}
			return entry.Completion.Task.WaitAsync(cancellationToken);
		}

		private async Task loadPictureAsync(PictureEntry entry)
		{
			try
			{
				RadarPicture? picture;
				// the load is shared by everyone waiting for the picture, so no caller's cancellation applies to it (the source has its own time-out)
				await mUpstream.WaitAsync();
				try { picture = await mSource.GetPictureAsync(entry.Key.Model, entry.Key.FrameTime, entry.Key.Level, entry.Key.Col, entry.Key.Row, CancellationToken.None); }
				finally { mUpstream.Release(); }
				lock (mPictureLock)
				{
					if (picture == null) entry.RetryAt = mTime.GetUtcNow() + sMissingPictureMemory;
					entry.Done = true;
					evictPictures();
				}
				entry.Completion.SetResult(picture);
			}
			catch (Exception ex)
			{
				// a failure is not remembered: the next request asks again
				lock (mPictureLock) removePicture(entry);
				// Only our own exceptions carry a message written to be safe; for any other the type is enough (an HTTP exception text can carry the request URL, and so the key).
				mLogger.LogWarning("Radar picture level {Level} {Col}/{Row} of frame {Frame} failed: {Error}", entry.Key.Level, entry.Key.Col, entry.Key.Row, entry.Key.FrameTime, ex is WeatherUpstreamException ? ex.Message : ex.GetType().Name);
				entry.Completion.SetException(ex);
			}
		}

		// call under mPictureLock
		private void removePicture(PictureEntry entry)
		{
			if (mPictures.TryGetValue(entry.Key, out var current) && current == entry) mPictures.Remove(entry.Key);
			if (entry.Node?.List != null) mPictureOrder.Remove(entry.Node);
		}

		// call under mPictureLock: drops the least recently used finished pictures
		private void evictPictures()
		{
			var node = mPictureOrder.Last;
			while (mPictures.Count > mMaxPictures && node != null)
			{
				var previous = node.Previous;
				if (mPictures.TryGetValue(node.Value, out var entry) && entry.Done) removePicture(entry);
				node = previous;
			}
		}

		public void Dispose()
		{
			mTiles.Dispose();
			mUpstream.Dispose();
		}

		private readonly IRadarPictureSource mSource;
		private readonly TimeProvider mTime;
		private readonly ILogger mLogger;
		private readonly int mMaxPictures;
		private readonly int mTileMinutes;
		private readonly SemaphoreSlim mUpstream;
		private readonly MemoryCache mTiles;
		private readonly object mTileLock = new();
		private readonly Dictionary<string, Task<byte[]>> mTilesInFlight = new();
		private readonly object mPictureLock = new();
		private readonly Dictionary<PictureKey, PictureEntry> mPictures = new();
		private readonly LinkedList<PictureKey> mPictureOrder = new();
		private readonly object mLatestLock = new();
		private readonly object mEdgeLock = new();
		private Task<long?>? mEdgeTask;
		private DateTimeOffset mEdgeExpires;
		private Task<long?>? mLatestTask;
		private DateTimeOffset mLatestExpires;
	}
}
