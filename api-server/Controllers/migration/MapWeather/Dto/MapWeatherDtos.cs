namespace api_server.MapWeather
{
	/// <summary>Answer of GET /api/map-weather/layers (companyMapWeather_spec.md section 4.1).</summary>
	public class MapWeatherLayersDto
	{
		/// <summary>False when the MapWeather:Enabled switch is off: <see cref="Layers"/> is then empty.</summary>
		public bool Enabled { get; set; }
		/// <summary>In the order of the dropdown.</summary>
		public List<MapWeatherLayerDto> Layers { get; set; } = [];
	}

	public class MapWeatherLayerDto
	{
		/// <summary>Stable id, for example "owm3.temperature"; the client stores the user's choice by it.</summary>
		public string Key { get; set; } = "";
		/// <summary>The dropdown label.</summary>
		public string Name { get; set; } = "";
		/// <summary>"field", "tiles" or "vehicles": how the client draws it.</summary>
		public string Kind { get; set; } = "";
		/// <summary>"openweather"; for display and logs only.</summary>
		public string Provider { get; set; } = "";
		public string Attribution { get; set; } = "";
		/// <summary>What the values are, which fixes the unit the client converts from: temperature (°C), precipitation-amount (mm), precipitation-rate (mm/h),
		/// snow-depth (m), wind-speed (m/s), radar-reflectivity (dBZ), cloud-cover (%), road-surface-temperature (°C).</summary>
		public string Quantity { get; set; } = "";
		/// <summary>Pairs of [value in the base unit of Quantity (number), CSS colour (string, alpha allowed)].</summary>
		public List<object[]> ColorStops { get; set; } = [];
		/// <summary>Default opacity of the layer, 0..1.</summary>
		public double Opacity { get; set; }
		/// <summary>"free" (the radar) or "pro" (everything else): the portal builds its free view from the free layers.</summary>
		public string Tier { get; set; } = "pro";
		public MapWeatherTimeDto Time { get; set; } = new();
		/// <summary>Kind "field" only.</summary>
		public MapWeatherFieldDto? Field { get; set; }
		/// <summary>Kind "tiles" only.</summary>
		public MapWeatherTilesDto? Tiles { get; set; }
		/// <summary>Kind "vehicles" only.</summary>
		public MapWeatherVehiclesDto? Vehicles { get; set; }
	}

	/// <summary>Which times the layer has. Version 1 asks only for "now".</summary>
	public class MapWeatherTimeDto
	{
		public int StepSeconds { get; set; }
		public int BackSeconds { get; set; }
		public int AheadSeconds { get; set; }
	}

	public class MapWeatherFieldDto
	{
		/// <summary>"scalar", "wind-speed" or "wind-direction".</summary>
		public string Variable { get; set; } = "";
	}

	public class MapWeatherTilesDto
	{
		public string LatestUrl { get; set; } = "";
		/// <summary>The timeline with the forecast (observed and model frames): use it in place of <see cref="LatestUrl"/>.</summary>
		public string FramesUrl { get; set; } = "";
		/// <summary>Has {time}, {z}, {x} and {y}.</summary>
		public string TileUrl { get; set; } = "";
		public int TileSize { get; set; }
		public int MinZoom { get; set; }
		public int MaxZoom { get; set; }
	}

	public class MapWeatherVehiclesDto
	{
		public string Url { get; set; } = "";
		public int RefreshSeconds { get; set; }
	}

	/// <summary>Answer of GET /api/map-weather/radar/latest.</summary>
	public class MapWeatherRadarLatestDto
	{
		/// <summary>Unix seconds of the newest published nowcast frame (a multiple of 600).</summary>
		public long Time { get; set; }
	}

	/// <summary>Answer of GET /api/map-weather/radar/frames: the radar timeline. Tiles up to <see cref="LatestObserved"/> are observed; from <see cref="ForecastFrom"/> to <see cref="ForecastUntil"/> they are the model's forecast (weaker and smoother, to be labelled as a forecast).</summary>
	public class MapWeatherRadarFramesDto
	{
		/// <summary>Unix seconds of the newest observed frame (what /radar/latest says).</summary>
		public long LatestObserved { get; set; }
		/// <summary>Unix seconds of the first forecast frame (LatestObserved + StepSeconds); null when there is no forecast.</summary>
		public long? ForecastFrom { get; set; }
		/// <summary>Unix seconds of the newest forecast frame that exists (it moves, about 6 hours ahead); null when there is no forecast.</summary>
		public long? ForecastUntil { get; set; }
		public int StepSeconds { get; set; }
	}

	/// <summary>Answer of GET /api/map-weather/road (section 4.5).</summary>
	public class MapWeatherRoadDto
	{
		public List<MapWeatherRoadItemDto> Items { get; set; } = [];
	}

	public class MapWeatherRoadItemDto
	{
		public int DeviceId { get; set; }
		/// <summary>Unix seconds of the provider's answer.</summary>
		public long Time { get; set; }
		/// <summary>The position that was asked about (so the client can tell how old it is).</summary>
		public double Latitude { get; set; }
		public double Longitude { get; set; }
		/// <summary>Provider value: 0 no report, 16 black ice warning, others passed on as they come.</summary>
		public int RoadState { get; set; }
		/// <summary>Road surface temperature in °C (converted from the provider's kelvin).</summary>
		public double? RoadTempC { get; set; }
		public double? AirTempC { get; set; }
		public double? PrecipitationMmH { get; set; }
		public double? WindMs { get; set; }
		public List<MapWeatherAlertDto> Alerts { get; set; } = [];
	}

	public class MapWeatherAlertDto
	{
		public string Event { get; set; } = "";
		/// <summary>0 unknown, 1 green, 2 yellow, 3 orange, 4 red.</summary>
		public int Level { get; set; }
		public string Sender { get; set; } = "";
	}
}
