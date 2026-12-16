using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;

namespace api_server.MapWeather
{
	/// <summary>Why a field request ended the way it did. Each member except <see cref="Done"/> is one answer of GET /api/map-weather/fields.</summary>
	public enum WeatherFieldOutcome
	{
		Done,
		/// <summary>The key names no field layer.</summary>
		UnknownLayer,
		/// <summary>The hour is not a multiple of 3600 or is outside the layer's time window.</summary>
		BadHour,
		/// <summary>The provider says the picture does not exist (for example a future hour not published yet).</summary>
		FrameMissing,
		/// <summary>The provider failed or timed out.</summary>
		ProviderFailed,
		/// <summary>The provider's key is not configured.</summary>
		NotConfigured,
	}

	public sealed record WeatherFieldResult(WeatherFieldOutcome Outcome, byte[]? Bytes = null, double Scale = 1, double Offset = 0, bool IsPast = false)
	{
		public static WeatherFieldResult Fail(WeatherFieldOutcome outcome) => new(outcome);
	}

	public interface IWeatherFieldService
	{
		/// <summary>The provider's picture for the layer <paramref name="key"/> and the hour, from the cache or one shared download. The bytes are the provider's, unchanged.</summary>
		Task<WeatherFieldResult> GetFieldAsync(string key, long hourUnixSeconds, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Validation, memory cache, single-flight and failure memory of the field pictures (spec section 4.3), in front of any <see cref="IWeatherFieldSource"/>.
	/// The cache is keyed by provider value and hour, so Wind Speed and Wind Direction share one download. A past hour is kept for a day, the current and
	/// future hours for 15 minutes; a failure is remembered for <see cref="MapWeatherOptions.FailureMemorySeconds"/> so a broken hour is not asked again by every user.
	/// </summary>
	public sealed class WeatherFieldService : IWeatherFieldService, IDisposable
	{
		public static readonly TimeSpan PastKeepFor = TimeSpan.FromDays(1);
		public static readonly TimeSpan CurrentKeepFor = TimeSpan.FromMinutes(15);

		public WeatherFieldService(IWeatherFieldSource source, MapWeatherOptions options, TimeProvider clock)
		{
			mSource = source;
			mOptions = options;
			mClock = clock;
			mCache = new MemoryCache(new MemoryCacheOptions { SizeLimit = Math.Max(1, options.FieldCacheMegabytes) * 1024L * 1024L });
		}

		public async Task<WeatherFieldResult> GetFieldAsync(string key, long hourUnixSeconds, CancellationToken cancellationToken)
		{
			var layer = WeatherLayerRegistry.Find(key);
			if (layer == null || layer.Kind != WeatherLayerKinds.Field) return WeatherFieldResult.Fail(WeatherFieldOutcome.UnknownLayer);

			var now = mClock.GetUtcNow().ToUnixTimeSeconds();
			var currentHour = now - now % layer.StepSeconds;
			if (hourUnixSeconds % layer.StepSeconds != 0
				|| hourUnixSeconds < currentHour - layer.BackSeconds
				|| hourUnixSeconds > currentHour + layer.AheadSeconds)
			{
				return WeatherFieldResult.Fail(WeatherFieldOutcome.BadHour);
			}
			var isPast = hourUnixSeconds < currentHour;

			var cacheKey = $"{WeatherLayerDefinition.Provider}/{layer.ProviderValue}/{hourUnixSeconds}";
			if (!mCache.TryGetValue(cacheKey, out Entry? entry) || entry == null)
			{
				// One download per picture, however many requests wait for it. It is not tied to any one caller's cancellation.
				var flight = mInFlight.GetOrAdd(cacheKey, _ => new Lazy<Task<Entry>>(() => downloadAsync(cacheKey, layer.ProviderValue!, hourUnixSeconds, isPast)));
				try
				{
					entry = await flight.Value.WaitAsync(cancellationToken);
				}
				finally
				{
					if (flight.IsValueCreated && flight.Value.IsCompleted) mInFlight.TryRemove(new KeyValuePair<string, Lazy<Task<Entry>>>(cacheKey, flight));
				}
			}

			return entry.Outcome switch
			{
				WeatherSourceOutcome.Ok => new(WeatherFieldOutcome.Done, entry.Bytes, layer.Scale, layer.Offset, isPast),
				WeatherSourceOutcome.NotFound => WeatherFieldResult.Fail(WeatherFieldOutcome.FrameMissing),
				WeatherSourceOutcome.NotConfigured => WeatherFieldResult.Fail(WeatherFieldOutcome.NotConfigured),
				_ => WeatherFieldResult.Fail(WeatherFieldOutcome.ProviderFailed),
			};
		}

		private async Task<Entry> downloadAsync(string cacheKey, string providerValue, long hour, bool isPast)
		{
			WeatherFieldPicture picture;
			try
			{
				picture = await mSource.GetPictureAsync(providerValue, hour, CancellationToken.None);
			}
			catch (Exception)
			{
				// A source must not throw; if one does it is a failure like any other (no exception text: it may carry a URL).
				picture = new(WeatherSourceOutcome.Failed);
			}
			var entry = new Entry(picture.Outcome, picture.Bytes);
			switch (picture.Outcome)
			{
				case WeatherSourceOutcome.Ok:
					mCache.Set(cacheKey, entry, new MemoryCacheEntryOptions { Size = Math.Max(1, picture.Bytes!.Length), AbsoluteExpirationRelativeToNow = isPast ? PastKeepFor : CurrentKeepFor });
					break;
				case WeatherSourceOutcome.NotConfigured:
					// A key may be set later without a restart; nothing to remember.
					break;
				default:
					mCache.Set(cacheKey, entry, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(mOptions.FailureMemorySeconds) });
					break;
			}
			return entry;
		}

		public void Dispose() => mCache.Dispose();

		private sealed record Entry(WeatherSourceOutcome Outcome, byte[]? Bytes);

		private readonly IWeatherFieldSource mSource;
		private readonly MapWeatherOptions mOptions;
		private readonly TimeProvider mClock;
		private readonly MemoryCache mCache;
		private readonly ConcurrentDictionary<string, Lazy<Task<Entry>>> mInFlight = new();
	}
}
