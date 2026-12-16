using System.Globalization;
using System.Net;

namespace api_server.MapWeather
{
	/// <summary>Downloads the radar pictures from OpenWeather Maps 3.0. The key goes in the query string (appid=) and is never logged: only the address without the query string is.</summary>
	public sealed class HttpRadarPictureSource : IRadarPictureSource
	{
		private const long MaxPictureBytes = 8 * 1024 * 1024;   // the pictures are 20-100 KB

		public HttpRadarPictureSource(IHttpClientFactory httpClientFactory, MapWeatherOptions options, ILogger<HttpRadarPictureSource> logger)
		{
			mHttpClientFactory = httpClientFactory;
			mOptions = options;
			mLogger = logger;
		}

		/// <summary>The address of a picture without the query string (and so without the key): {base}/{model}/{yyyy}/{mm}/{dd}/{hh}/{mm}/{level}/{col}/{row}.webp</summary>
		public static string BuildAddress(string baseUrl, string model, long frameTime, int level, int col, int row)
		{
			var time = DateTimeOffset.FromUnixTimeSeconds(frameTime).UtcDateTime;
			return string.Create(CultureInfo.InvariantCulture, $"{baseUrl.TrimEnd('/')}/{model}/{time:yyyy}/{time:MM}/{time:dd}/{time:HH}/{time:mm}/{level}/{col}/{row}.webp");
		}

		public async Task<RadarPicture?> GetPictureAsync(string model, long frameTime, int level, int col, int row, CancellationToken cancellationToken)
		{
			var key = mOptions.ResolveMapsApiKey();
			if (key == null) throw new RadarUpstreamException($"No API key: set the {MapWeatherOptions.MapsApiKeyEnvironmentVariable} environment variable.") { IsNotConfigured = true };
			var address = BuildAddress(mOptions.OpenWeather.RadarBaseUrl, model, frameTime, level, col, row);
			var timeout = TimeSpan.FromSeconds(Math.Max(1, mOptions.UpstreamTimeoutSeconds));
			using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeoutSource.CancelAfter(timeout);
			byte[] bytes;
			try
			{
				using var client = mHttpClientFactory.CreateClient(OpenWeatherFieldSource.HttpClientName);
				using var response = await client.GetAsync($"{address}?appid={Uri.EscapeDataString(key)}", HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token);
				if (response.StatusCode == HttpStatusCode.NotFound) return null;
				if (!response.IsSuccessStatusCode)
					throw new RadarUpstreamException($"Radar picture {address} answered HTTP {(int)response.StatusCode}.");
				if (response.Content.Headers.ContentLength > MaxPictureBytes)
					throw new RadarUpstreamException($"Radar picture {address} is unreasonably large ({response.Content.Headers.ContentLength} bytes).");
				bytes = await response.Content.ReadAsByteArrayAsync(timeoutSource.Token);
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				throw new RadarUpstreamException($"Radar picture {address} timed out after {timeout.TotalSeconds:0} s.");
			}
			catch (HttpRequestException ex)
			{
				// the message of an HttpRequestException does not carry the query string, but keep it out of ours regardless
				throw new RadarUpstreamException($"Radar picture {address} could not be fetched ({ex.HttpRequestError}).", ex);
			}

			var picture = RadarPictureDecoder.Decode(bytes, out var problem);
			if (picture == null) mLogger.LogWarning("Radar picture {Address} is unusable: {Problem}", address, problem);
			return picture;
		}

		private readonly IHttpClientFactory mHttpClientFactory;
		private readonly MapWeatherOptions mOptions;
		private readonly ILogger mLogger;
	}
}
