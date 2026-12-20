namespace api_server.MapWeather
{
	/// <summary>
	/// Answer of GET /api/map-weather/forecast (companyMapWeather_v2_plan.md S3): the forecast for one place in metric units (°C, m/s, mm, mm/h, m, percent), trimmed from the provider's answer.
	/// Alerts are not in it (they come from the alert feeder). The client converts the units as it does for the layers. Values the provider did not send are omitted.
	/// </summary>
	public class MapWeatherForecastDto
	{
		/// <summary>IANA name, for example "America/Chicago".</summary>
		public string Timezone { get; set; } = "";
		/// <summary>Seconds east of UTC at the place.</summary>
		public int TimezoneOffsetSeconds { get; set; }
		/// <summary>Unix seconds of the provider's current observation.</summary>
		public long Time { get; set; }
		public string Attribution { get; set; } = "";
		public MapWeatherForecastCurrentDto Current { get; set; } = new();
		/// <summary>The next 60 minutes of precipitation; omitted where the provider has no minute data.</summary>
		public List<MapWeatherForecastMinuteDto>? Minutely { get; set; }
		/// <summary>The next 48 hours.</summary>
		public List<MapWeatherForecastHourDto> Hourly { get; set; } = [];
		/// <summary>The next 8 days.</summary>
		public List<MapWeatherForecastDayDto> Daily { get; set; } = [];
	}

	public class MapWeatherForecastCurrentDto
	{
		public long Time { get; set; }
		public double? TemperatureC { get; set; }
		public double? FeelsLikeC { get; set; }
		public double? HumidityPercent { get; set; }
		public double? WindMs { get; set; }
		public double? GustMs { get; set; }
		public double? WindDirectionDeg { get; set; }
		public double? CloudsPercent { get; set; }
		public double? VisibilityM { get; set; }
		public double? UvIndex { get; set; }
		/// <summary>OpenWeather condition id (200 thunderstorm ... 800 clear ... 804 overcast).</summary>
		public int? ConditionId { get; set; }
		/// <summary>OpenWeather icon code, for example "10d".</summary>
		public string? Icon { get; set; }
		/// <summary>English text of the condition, for example "light rain".</summary>
		public string? Description { get; set; }
	}

	public class MapWeatherForecastMinuteDto
	{
		public long Time { get; set; }
		public double PrecipitationMmH { get; set; }
	}

	public class MapWeatherForecastHourDto
	{
		public long Time { get; set; }
		public double? TemperatureC { get; set; }
		public double? FeelsLikeC { get; set; }
		/// <summary>Probability of precipitation, 0..1.</summary>
		public double? PrecipitationProbability { get; set; }
		public double? RainMmH { get; set; }
		public double? SnowMmH { get; set; }
		public double? WindMs { get; set; }
		public double? GustMs { get; set; }
		public double? WindDirectionDeg { get; set; }
		public double? CloudsPercent { get; set; }
		public int? ConditionId { get; set; }
		public string? Icon { get; set; }
		public string? Description { get; set; }
	}

	public class MapWeatherForecastDayDto
	{
		/// <summary>Unix seconds of noon local time of the day (the provider's value).</summary>
		public long Time { get; set; }
		public double? MinC { get; set; }
		public double? MaxC { get; set; }
		public double? PrecipitationProbability { get; set; }
		/// <summary>Rain of the whole day in mm.</summary>
		public double? RainMm { get; set; }
		/// <summary>Snow of the whole day in mm.</summary>
		public double? SnowMm { get; set; }
		public double? WindMs { get; set; }
		public double? GustMs { get; set; }
		public double? WindDirectionDeg { get; set; }
		public string? Summary { get; set; }
		public int? ConditionId { get; set; }
		public string? Icon { get; set; }
	}
}
