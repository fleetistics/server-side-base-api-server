namespace api_server.MapWeather
{
	/// <summary>
	/// Configuration section <c>MapWeather</c> (companyMapWeather_spec.md section 7). Every value is optional.
	/// <para>
	/// The OpenWeather keys are never logged, returned or put in an error. Priority (as the spec says, the opposite of <c>AiModelSettings</c>):
	/// the environment variable wins over the setting, so a deployment's environment overrides a key written in a settings file.
	/// </para>
	/// </summary>
	public sealed class MapWeatherOptions
	{
		public const string SectionName = "MapWeather";
		public const string MapsApiKeyEnvironmentVariable = "OPENWEATHER_MAPS_API_KEY";
		public const string RoadRiskApiKeyEnvironmentVariable = "OPENWEATHER_ROADRISK_API_KEY";

		/// <summary>The one switch: false hides weather for everyone (layer list empty, every data endpoint 404).</summary>
		public bool Enabled { get; set; } = true;

		public OpenWeatherOptions OpenWeather { get; set; } = new();

		/// <summary>Size limit of the memory cache of field pictures.</summary>
		public int FieldCacheMegabytes { get; set; } = 64;
		public int RadarMaxCachedPictures { get; set; } = 24;
		public int RadarTileCacheMinutes { get; set; } = 30;
		/// <summary>Requests to one provider at the same time.</summary>
		public int UpstreamConcurrency { get; set; } = 6;
		public int UpstreamTimeoutSeconds { get; set; } = 15;
		public int RoadRefreshMinutes { get; set; } = 15;
		public double RoadMoveKm { get; set; } = 5;
		public int RoadBatchSize { get; set; } = 50;
		public int RoadAnswerSeconds { get; set; } = 8;

		/// <summary>How long a failed field picture is remembered, so a broken hour is not asked again by every user.</summary>
		public int FailureMemorySeconds { get; set; } = 60;

		public static MapWeatherOptions Load(IConfiguration configuration)
		{
			var options = new MapWeatherOptions();
			configuration.GetSection(SectionName).Bind(options);
			return options;
		}

		/// <summary>Key A (3.0 frames and radar): the environment variable, else the setting; null when neither is set. Trimmed.</summary>
		public string? ResolveMapsApiKey() => Resolve(MapsApiKeyEnvironmentVariable, OpenWeather.MapsApiKey);

		/// <summary>Key B (Road Risk): the environment variable, else the setting; null when neither is set. Trimmed.</summary>
		public string? ResolveRoadRiskApiKey() => Resolve(RoadRiskApiKeyEnvironmentVariable, OpenWeather.RoadRiskApiKey);

		private static string? Resolve(string environmentVariable, string? setting)
		{
			var fromEnvironment = Environment.GetEnvironmentVariable(environmentVariable);
			if (!string.IsNullOrWhiteSpace(fromEnvironment)) return fromEnvironment.Trim();
			return string.IsNullOrWhiteSpace(setting) ? null : setting.Trim();
		}

		/// <summary>The start-up log lines: whether weather is on, and for each key WHERE it comes from. Never any part of a key.</summary>
		public string Describe()
		{
			return $"Map weather: {(Enabled ? "on" : "off")}. Maps key {describeKey(MapsApiKeyEnvironmentVariable, OpenWeather.MapsApiKey, "frames and radar")}. "
				+ $"Road Risk key {describeKey(RoadRiskApiKeyEnvironmentVariable, OpenWeather.RoadRiskApiKey, "road conditions")}.";
		}

		private static string describeKey(string environmentVariable, string? setting, string layers)
		{
			if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(environmentVariable))) return $"from the {environmentVariable} environment variable";
			if (!string.IsNullOrWhiteSpace(setting)) return $"from the {SectionName}:OpenWeather setting";
			return $"MISSING ({environmentVariable} is not set; {layers} answer 503)";
		}
	}

	/// <summary>Section <c>MapWeather:OpenWeather</c>.</summary>
	public sealed class OpenWeatherOptions
	{
		public string? MapsApiKey { get; set; }
		public string? RoadRiskApiKey { get; set; }
		public string FramesBaseUrl { get; set; } = "https://maps.openweathermap.org/maps/3.0/gfs025";
		public string RadarBaseUrl { get; set; } = "https://maps.openweathermap.org/maps/3.0/radars";
		public string RoadRiskUrl { get; set; } = "https://api.openweathermap.org/data/2.5/roadrisk";
	}
}
