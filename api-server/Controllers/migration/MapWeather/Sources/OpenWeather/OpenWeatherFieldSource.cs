using System.Net;
using System.Globalization;

namespace api_server.MapWeather
{
	/// <summary>
	/// OpenWeather Maps 3.0 data frames, key A: one greyscale JPEG per layer and hour, the whole world in Web Mercator.
	/// The key goes only into the query string of the provider's request and is never logged: failures are logged with the layer and hour, not the URL or the exception text.
	/// </summary>
	public sealed class OpenWeatherFieldSource : IWeatherFieldSource
	{
		public const string HttpClientName = "MapWeather.OpenWeather";

		public OpenWeatherFieldSource(IHttpClientFactory httpClients, MapWeatherOptions options, OpenWeatherUpstreamLimiter limiter, ILogger<OpenWeatherFieldSource> logger)
		{
			mHttpClients = httpClients;
			mOptions = options;
			mLimiter = limiter;
			mLogger = logger;
		}

		public async Task<WeatherFieldPicture> GetPictureAsync(string providerValue, long hourUnixSeconds, CancellationToken cancellationToken)
		{
			var key = mOptions.ResolveMapsApiKey();
			if (key == null) return new(WeatherSourceOutcome.NotConfigured);

			var time = DateTimeOffset.FromUnixTimeSeconds(hourUnixSeconds).UtcDateTime;
			var url = string.Create(CultureInfo.InvariantCulture,
				$"{mOptions.OpenWeather.FramesBaseUrl.TrimEnd('/')}/{providerValue}/{time:yyyy}/{time:MM}/{time:dd}/{time:HH}/00/0/0/0.jpg?appid={Uri.EscapeDataString(key)}");
			try
			{
				using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				timeout.CancelAfter(TimeSpan.FromSeconds(mOptions.UpstreamTimeoutSeconds));
				using var slot = await mLimiter.EnterAsync(timeout.Token);
				var client = mHttpClients.CreateClient(HttpClientName);
				using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
				if (response.StatusCode == HttpStatusCode.NotFound)
				{
					return new(WeatherSourceOutcome.NotFound);
				}
				if (!response.IsSuccessStatusCode)
				{
					mLogger.LogWarning("OpenWeather frame {Layer} {Hour} answered HTTP {Status}", providerValue, hourUnixSeconds, (int)response.StatusCode);
					return new(WeatherSourceOutcome.Failed);
				}
				var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token);
				// A JPEG starts with FF D8; anything else (an HTML error page with a 200) is not a frame.
				if (bytes.Length < 3 || bytes[0] != 0xFF || bytes[1] != 0xD8)
				{
					mLogger.LogWarning("OpenWeather frame {Layer} {Hour} was not a JPEG", providerValue, hourUnixSeconds);
					return new(WeatherSourceOutcome.Failed);
				}
				return new(WeatherSourceOutcome.Ok, bytes);
			}
			catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
			{
				// Only the type: the text of an HTTP exception can carry the request URI, and so the key.
				mLogger.LogWarning("OpenWeather frame {Layer} {Hour} failed: {ExceptionType}", providerValue, hourUnixSeconds, ex.GetType().Name);
				return new(WeatherSourceOutcome.Failed);
			}
		}

		private readonly IHttpClientFactory mHttpClients;
		private readonly MapWeatherOptions mOptions;
		private readonly OpenWeatherUpstreamLimiter mLimiter;
		private readonly ILogger mLogger;
	}

	/// <summary>At most <see cref="MapWeatherOptions.UpstreamConcurrency"/> requests at once to one provider (the maps host: frames and radar share it).</summary>
	public sealed class OpenWeatherUpstreamLimiter
	{
		public OpenWeatherUpstreamLimiter(MapWeatherOptions options)
		{
			mSemaphore = new SemaphoreSlim(Math.Max(1, options.UpstreamConcurrency));
		}

		public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
		{
			await mSemaphore.WaitAsync(cancellationToken);
			return new Slot(mSemaphore);
		}

		private sealed class Slot(SemaphoreSlim semaphore) : IDisposable
		{
			private int mDisposed;
			public void Dispose()
			{
				if (Interlocked.Exchange(ref mDisposed, 1) == 0) semaphore.Release();
			}
		}

		private readonly SemaphoreSlim mSemaphore;
	}
}
