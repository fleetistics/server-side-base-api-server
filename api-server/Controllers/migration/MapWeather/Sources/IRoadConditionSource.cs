namespace api_server.MapWeather
{
	/// <summary>A place and time to ask the road state of. <paramref name="Key"/> is the caller's own id for the point (a device id), handed back unchanged.</summary>
	public sealed record RoadPoint(int Key, double Latitude, double Longitude, long Time);

	public sealed record RoadAlert(string Event, int Level, string Sender);

	/// <summary>The provider's answer for one point. Temperatures are in °C (the source converts); null where the provider gave no value.</summary>
	public sealed record RoadReading(int Key, long Time, int RoadState, double? RoadTempC, double? AirTempC, double? PrecipitationMmH, double? WindMs, IReadOnlyList<RoadAlert> Alerts);

	/// <summary>Road and weather values for a list of points and times.</summary>
	public interface IRoadConditionSource
	{
		/// <summary>
		/// One batch of points. Returns a reading for each point the provider answered for (a point may be missing). Throws <see cref="WeatherUpstreamException"/>
		/// when the provider fails or times out (<see cref="WeatherUpstreamException.IsNotConfigured"/> when its key is missing); the message never contains a key.
		/// </summary>
		Task<IReadOnlyList<RoadReading>> GetAsync(IReadOnlyList<RoadPoint> points, CancellationToken cancellationToken);
	}
}
