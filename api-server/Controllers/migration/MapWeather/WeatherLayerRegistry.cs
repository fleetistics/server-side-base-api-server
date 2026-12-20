namespace api_server.MapWeather
{
	/// <summary>The kinds of layer: how the client draws it (companyMapWeather_spec.md section 4.1).</summary>
	public static class WeatherLayerKinds
	{
		public const string Field = "field";
		public const string Tiles = "tiles";
		public const string Vehicles = "vehicles";
	}

	public static class WeatherLayerTiers
	{
		public const string Free = "free";
		public const string Pro = "pro";
	}

	/// <summary>One layer: what the portal is told (the DTO) plus what only the server needs (the provider value, scale and offset).</summary>
	public sealed record WeatherLayerDefinition(
		string Key,
		string Name,
		string Kind,
		string Quantity,
		IReadOnlyList<(double Value, string Color)> ColorStops,
		double Opacity,
		int StepSeconds,
		int BackSeconds,
		int AheadSeconds,
		string? FieldVariable = null,
		/// <summary>Kind "field": the frame path at the provider ("temperature", "wind"); two layers with the same value share one download.</summary>
		string? ProviderValue = null,
		/// <summary>Kind "field": the file's own unit to the Quantity's base unit, shown = file * Scale + Offset.</summary>
		double Scale = 1,
		double Offset = 0,
		/// <summary>"free" (radar only) or "pro": the portal builds its free view from the free layers; a later service check can use it on the server.</summary>
		string Tier = WeatherLayerTiers.Pro)
	{
		public const string Provider = "openweather";
		public const string Attribution = "Weather data © OpenWeather";
	}

	/// <summary>
	/// The list of layers (section 4.2). In version 1 it is code, not database rows. A per-role or per-company list later filters <see cref="All"/>; nothing else changes.
	/// The colour stops are MF5's (owm3-frames.ts, RadarColorRamp.cs) with the values in the base unit of the quantity.
	/// </summary>
	public static class WeatherLayerRegistry
	{
		public const int FieldStepSeconds = 3600;
		public const int FieldBackSeconds = 30 * 86400;
		public const int FieldAheadSeconds = 7 * 86400;
		public const int RadarStepSeconds = 600;
		public const int RadarBackSeconds = 2 * 3600;
		public const int RoadRefreshSeconds = 300;
		public const string RadarLatestUrl = "/api/map-weather/radar/latest";
		public const string RadarFramesUrl = "/api/map-weather/radar/frames";
		public const string RadarTileUrl = "/api/map-weather/radar/{time}/{z}/{x}/{y}.png";
		public const string RoadUrl = "/api/map-weather/road";

		private static readonly (double, string)[] RainStops =
		[
			(0, "rgba(0,0,0,0)"), (0.4, "rgba(135,206,250,0.2)"), (0.5, "rgba(0,140,255,0.3)"), (1, "rgba(0,200,160,0.5)"), (2.5, "rgba(0,180,60,0.6)"),
			(7.5, "rgba(255,220,0,0.78)"), (15, "rgba(255,140,0,0.86)"), (30, "rgba(220,38,127,0.93)"), (40, "rgba(128,0,200,0.98)"),
		];

		private static readonly (double, string)[] WindStops =
		[
			(0, "rgb(225,240,255)"), (4.5, "rgb(150,205,240)"), (10.5, "rgb(70,160,200)"), (16.5, "rgb(90,190,110)"), (22.5, "rgb(245,215,70)"), (30, "rgb(220,40,40)"),
		];

		/// <summary>The radar ramp in dBZ (RadarColorRamp, the same as the tile renderer's); the legend only says "light" to "heavy".</summary>
		private static readonly (double, string)[] RadarStops =
		[
			(0, "rgba(40,16,158,0)"), (2, "rgba(40,16,158,0.078)"), (6, "rgba(40,16,158,0.392)"), (10, "rgba(0,101,154,0.706)"), (15, "rgba(0,144,147,0.863)"),
			(19, "rgba(0,179,125,0.941)"), (24, "rgba(117,208,89,1)"), (26, "rgba(220,220,30,1)"), (29, "rgba(244,202,8,1)"), (32, "rgba(245,168,24,1)"),
			(35, "rgba(236,130,63,1)"), (38, "rgba(205,75,75,1)"), (41, "rgba(182,45,100,1)"), (44, "rgba(156,16,109,1)"), (47, "rgba(125,0,108,1)"),
			(50, "rgba(92,0,100,1)"), (100, "rgba(0,0,0,1)"),
		];

		private static readonly (double, string)[] CloudStops =
		[
			(0, "rgba(200,205,212,0)"), (50, "rgba(200,205,212,0)"), (60, "rgba(190,196,205,0.45)"), (80, "rgba(160,167,178,0.75)"), (100, "rgba(120,127,140,1)"),
		];

		/// <summary>Road surface temperature in °C: the colour of the road badge on a vehicle.</summary>
		private static readonly (double, string)[] RoadTempStops =
		[
			(-20, "rgb(130,20,160)"), (-10, "rgb(40,60,200)"), (0, "rgb(70,190,230)"), (10, "rgb(100,200,100)"), (25, "rgb(250,230,70)"), (40, "rgb(245,140,40)"), (55, "rgb(200,30,30)"),
		];

		/// <summary>In the order of the dropdown (the client adds "None" itself).</summary>
		public static readonly IReadOnlyList<WeatherLayerDefinition> All =
		[
			new("owm3.radar", "Radar", WeatherLayerKinds.Tiles, "radar-reflectivity", RadarStops, 0.8, RadarStepSeconds, RadarBackSeconds, 0, Tier: WeatherLayerTiers.Free),
			field("owm3.precipitation", "Accumulated Precipitation", "precipitation-amount", RainStops, "scalar", "precipitation"),
			// The file holds mm per second; Scale 3600 gives the base unit mm/h.
			field("owm3.precipitation_intensity", "Precipitation Intensity", "precipitation-rate", RainStops, "scalar", "precipitation_intensity", scale: 3600),
			field("owm3.snow_depth", "Depth of Snow", "snow-depth",
				[(0, "rgba(0,0,0,0)"), (0.01, "#e0f3f8"), (0.05, "#abd9e9"), (0.15, "#74add1"), (0.3, "#4575b4"), (0.5, "#313695"), (1, "#1a1a6e"), (2, "#0d0d3d")],
				"scalar", "snow_depth"),
			field("owm3.temperature", "Temperature", "temperature",
				[(-40, "rgb(130,20,160)"), (-23, "rgb(40,60,200)"), (-10, "rgb(70,190,230)"), (2.5, "rgb(100,200,100)"), (15, "rgb(250,230,70)"), (28, "rgb(245,140,40)"), (45, "rgb(200,30,30)")],
				"scalar", "temperature"),
			new("owm.road", "Road Conditions", WeatherLayerKinds.Vehicles, "road-surface-temperature", RoadTempStops, 1, 0, 0, 0),
			field("owm3.wind_speed", "Wind Speed", "wind-speed", WindStops, "wind-speed", "wind"),
			// Its arrows are coloured by speed, so it carries the speed stops.
			field("owm3.wind_direction", "Wind Direction", "wind-speed", WindStops, "wind-direction", "wind"),
			// Percent 0..100 straight from the file (EXIF data_min 0, data_max 100, checked live 18 Dec); a grey veil, transparent under 50 % as the designer's prototype has it.
			field("owm3.clouds", "Clouds", "cloud-cover", CloudStops, "scalar", "clouds", opacity: 0.42),
		];

		public static WeatherLayerDefinition? Find(string? key) => All.FirstOrDefault(l => l.Key == key);

		private static WeatherLayerDefinition field(string key, string name, string quantity, (double, string)[] stops, string variable, string providerValue, double scale = 1, double opacity = 0.5) =>
			new(key, name, WeatherLayerKinds.Field, quantity, stops, opacity, FieldStepSeconds, FieldBackSeconds, FieldAheadSeconds, variable, providerValue, scale);

		/// <summary>The layer list the portal gets (the same for every caller in version 1).</summary>
		public static MapWeatherLayersDto ToDto(bool enabled)
		{
			var dto = new MapWeatherLayersDto { Enabled = enabled };
			if (!enabled) return dto;
			foreach (var layer in All)
			{
				var item = new MapWeatherLayerDto
				{
					Key = layer.Key,
					Name = layer.Name,
					Kind = layer.Kind,
					Provider = WeatherLayerDefinition.Provider,
					Attribution = WeatherLayerDefinition.Attribution,
					Quantity = layer.Quantity,
					ColorStops = layer.ColorStops.Select(s => new object[] { s.Value, s.Color }).ToList(),
					Opacity = layer.Opacity,
					Tier = layer.Tier,
					Time = new MapWeatherTimeDto { StepSeconds = layer.StepSeconds, BackSeconds = layer.BackSeconds, AheadSeconds = layer.AheadSeconds },
				};
				switch (layer.Kind)
				{
					case WeatherLayerKinds.Field:
						item.Field = new MapWeatherFieldDto { Variable = layer.FieldVariable! };
						break;
					case WeatherLayerKinds.Tiles:
						item.Tiles = new MapWeatherTilesDto { LatestUrl = RadarLatestUrl, FramesUrl = RadarFramesUrl, TileUrl = RadarTileUrl, TileSize = 256, MinZoom = 0, MaxZoom = 12 };
						break;
					case WeatherLayerKinds.Vehicles:
						item.Vehicles = new MapWeatherVehiclesDto { Url = RoadUrl, RefreshSeconds = RoadRefreshSeconds };
						break;
				}
				dto.Layers.Add(item);
			}
			return dto;
		}
	}
}
