namespace api_server.MapWeather
{
	/// <summary>Where radar pictures come from (OpenWeather in production, a fake in the tests).</summary>
	public interface IRadarPictureSource
	{
		/// <summary>
		/// One picture of a frame. Null = there is none (not published, HTTP 404) or it is unusable. Any other failure (network, HTTP error, timeout) throws, so it is not mistaken for "no data".
		/// </summary>
		/// <param name="model">"nowcast"</param>
		/// <param name="frameTime">Unix seconds, a multiple of 600</param>
		Task<RadarPicture?> GetPictureAsync(string model, long frameTime, int level, int col, int row, CancellationToken cancellationToken);
	}

	/// <summary>The radar upstream failed (not "no picture"): network error, HTTP error, timeout or no key. The message never contains the key.</summary>
	public class RadarUpstreamException : WeatherUpstreamException
	{
		public RadarUpstreamException(string message, Exception? inner = null) : base(message, inner) { }
	}
}
