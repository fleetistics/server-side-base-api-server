namespace api_server.MapWeather
{
	/// <summary>A provider call failed (not "there is no data"): network error, HTTP error, timeout or no key. The message never contains a key.</summary>
	public class WeatherUpstreamException : Exception
	{
		public WeatherUpstreamException(string message, Exception? inner = null) : base(message, inner) { }

		/// <summary>True when the failure is that the provider's key is not configured (the endpoint answers 503, not 502).</summary>
		public bool IsNotConfigured { get; init; }
	}

	/// <summary>Map tiles of a time-stepped picture such as radar: which frame is the newest, and a PNG tile of a frame.</summary>
	public interface IWeatherTileSource
	{
		/// <summary>The newest published frame (unix seconds), or null when none was found. Throws <see cref="WeatherUpstreamException"/> when the provider fails.</summary>
		Task<long?> GetLatestFrameAsync(CancellationToken cancellationToken);

		/// <summary>
		/// <paramref name="model"/> is "nowcast" (observed) or "forecast" (the model). The PNG (256 x 256) of the XYZ tile of a frame; a transparent tile where there is no echo. Throws <see cref="WeatherUpstreamException"/> when the
		/// provider fails; that is not remembered, so the next request tries again.
		/// </summary>
		Task<byte[]> RenderTileAsync(string model, long frameTime, int z, int x, int y, CancellationToken cancellationToken);

		/// <summary>
		/// The newest forecast-model frame that exists (unix seconds, a multiple of 600), looking forward from now; null when there is none. The edge moves (about 6 hours ahead,
		/// updated after each model run), so the answer is kept for 5 minutes. Throws <see cref="WeatherUpstreamException"/> when the provider fails.
		/// </summary>
		Task<long?> GetForecastEdgeAsync(CancellationToken cancellationToken);
	}
}
