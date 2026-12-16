namespace api_server.MapWeather
{
	/// <summary>Writes the one start-up line that says whether weather is on and which provider keys are missing (never a key).</summary>
	public sealed class MapWeatherStartupLog : IHostedService
	{
		public MapWeatherStartupLog(MapWeatherOptions options, ILogger<MapWeatherStartupLog> logger)
		{
			mOptions = options;
			mLogger = logger;
		}

		public Task StartAsync(CancellationToken cancellationToken)
		{
			mLogger.LogInformation("{MapWeather}", mOptions.Describe());
			return Task.CompletedTask;
		}

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		private readonly MapWeatherOptions mOptions;
		private readonly ILogger mLogger;
	}
}
