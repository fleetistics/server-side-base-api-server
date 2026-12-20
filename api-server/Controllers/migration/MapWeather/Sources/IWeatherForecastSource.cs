namespace api_server.MapWeather
{
	/// <summary>
	/// The provider answered 401: for One Call that means the key's account has no "One Call by Call" subscription (seen on 18 Dec 2026 with the Road Risk key), or the key is wrong.
	/// The endpoint answers 503 <c>ForecastNotSubscribed</c>. The message never contains a key.
	/// </summary>
	public sealed class WeatherForecastNotSubscribedException : WeatherUpstreamException
	{
		public WeatherForecastNotSubscribedException() : base("The forecast provider refused the key (HTTP 401): the account needs the One Call subscription.") { }
	}

	/// <summary>The forecast for a point, from any provider. The answer is our own trimmed DTO, so a provider swap changes only the implementation.</summary>
	public interface IWeatherForecastSource
	{
		/// <summary>
		/// The forecast at the coordinates. Throws <see cref="WeatherForecastNotSubscribedException"/> for a refused key, and <see cref="WeatherUpstreamException"/> for any other failure
		/// (network, HTTP error, timeout, no key with <c>IsNotConfigured</c>, an answer that cannot be read).
		/// </summary>
		Task<MapWeatherForecastDto> GetForecastAsync(double latitude, double longitude, CancellationToken cancellationToken);
	}
}
