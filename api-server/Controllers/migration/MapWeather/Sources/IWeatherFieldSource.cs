namespace api_server.MapWeather
{
	/// <summary>How a provider call ended. Providers never throw for these; the service maps them to answers.</summary>
	public enum WeatherSourceOutcome
	{
		/// <summary>The data came back.</summary>
		Ok,
		/// <summary>The provider says it has nothing for this request (a frame not published yet, or no longer kept).</summary>
		NotFound,
		/// <summary>The provider failed, timed out or sent something unusable.</summary>
		Failed,
		/// <summary>The key for this provider is not configured.</summary>
		NotConfigured,
	}

	public sealed record WeatherFieldPicture(WeatherSourceOutcome Outcome, byte[]? Bytes = null);

	/// <summary>The picture of a data layer for one hour, as the provider's own bytes (the value range is in its EXIF, so it is never re-encoded).</summary>
	public interface IWeatherFieldSource
	{
		/// <summary>
		/// The provider's picture of <paramref name="providerValue"/> (for example "temperature") for the hour starting at <paramref name="hourUnixSeconds"/>.
		/// Never throws for a provider problem: the outcome says what happened. Bytes only with <see cref="WeatherSourceOutcome.Ok"/>.
		/// </summary>
		Task<WeatherFieldPicture> GetPictureAsync(string providerValue, long hourUnixSeconds, CancellationToken cancellationToken);
	}
}
