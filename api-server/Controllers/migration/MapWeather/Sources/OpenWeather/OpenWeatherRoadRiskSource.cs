using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace api_server.MapWeather
{
	/// <summary>
	/// OpenWeather Road Risk, key B: <c>POST {RoadRiskUrl}?appid=KEY</c> with <c>{"track":[{"lat","lon","dt"}...]}</c>, one answer per point.
	/// The key goes only into the query string; failures say the HTTP status or the exception type, never the URL or the exception text.
	/// <para>
	/// The answer is read defensively (companyMapWeather_spec.md section 2: the page is thin on detail): a JSON array, or an object holding one, with one entry per
	/// point in NO fixed order (see <see cref="Parse"/>); an entry carries <c>dt</c>, <c>coord</c> ([lon, lat]), <c>weather</c> (temp, wind_speed m/s, precipitation_intensity mm/h), <c>road</c> (state, temp) and <c>alerts</c>.
	/// Temperatures come in kelvin and are converted to °C here.
	/// </para>
	/// </summary>
	public sealed class OpenWeatherRoadRiskSource : IRoadConditionSource
	{
		public OpenWeatherRoadRiskSource(IHttpClientFactory httpClients, MapWeatherOptions options, ILogger<OpenWeatherRoadRiskSource> logger)
		{
			mHttpClients = httpClients;
			mOptions = options;
			mLogger = logger;
		}

		public async Task<IReadOnlyList<RoadReading>> GetAsync(IReadOnlyList<RoadPoint> points, CancellationToken cancellationToken)
		{
			var key = mOptions.ResolveRoadRiskApiKey();
			if (key == null)
			{
				throw new WeatherUpstreamException($"No Road Risk API key: set the {MapWeatherOptions.RoadRiskApiKeyEnvironmentVariable} environment variable.") { IsNotConfigured = true };
			}
			var body = new { track = points.Select(p => new { lat = p.Latitude, lon = p.Longitude, dt = p.Time }).ToList() };
			var url = $"{mOptions.OpenWeather.RoadRiskUrl}?appid={Uri.EscapeDataString(key)}";
			string text;
			try
			{
				using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, mOptions.UpstreamTimeoutSeconds)));
				var client = mHttpClients.CreateClient(OpenWeatherFieldSource.HttpClientName);
				using var response = await client.PostAsJsonAsync(url, body, timeout.Token);
				if (!response.IsSuccessStatusCode) throw new WeatherUpstreamException($"Road Risk answered HTTP {(int)response.StatusCode}.");
				text = await response.Content.ReadAsStringAsync(timeout.Token);
			}
			catch (WeatherUpstreamException)
			{
				throw;
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				throw new WeatherUpstreamException("Road Risk timed out.");
			}
			catch (Exception ex) when (ex is HttpRequestException or IOException)
			{
				// Only the kind: the text of an HTTP exception can carry the request URL, and so the key.
				throw new WeatherUpstreamException($"Road Risk could not be reached ({ex.GetType().Name}).");
			}

			try
			{
				return Parse(text, points);
			}
			catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
			{
				mLogger.LogWarning("Road Risk answer could not be read: {ExceptionType}", ex.GetType().Name);
				throw new WeatherUpstreamException("Road Risk sent an answer that could not be read.");
			}
		}

		/// <summary>
		/// The readings of an answer. The provider does NOT answer in the order sent (checked live on 16 Dec: five points came back in a different order on every call),
		/// so each entry is matched to a point by its own <c>coord</c> ([lon, lat]) and <c>dt</c>, never by position. An entry that matches no point is dropped, and a point
		/// with no entry has no reading. Only an entry without a <c>coord</c> falls back to its position.
		/// </summary>
		public static IReadOnlyList<RoadReading> Parse(string json, IReadOnlyList<RoadPoint> points)
		{
			var root = JsonNode.Parse(json);
			var entries = root as JsonArray
				?? (root as JsonObject)?.Select(p => p.Value).OfType<JsonArray>().FirstOrDefault()
				?? throw new JsonException("Not a list.");
			var readings = new List<RoadReading>();
			var used = new bool[points.Count];
			for (var i = 0; i < entries.Count; i++)
			{
				if (entries[i] is not JsonObject entry) continue;
				var index = findPoint(entry, i, points, used);
				if (index < 0) continue;
				used[index] = true;
				var road = entry["road"] as JsonObject;
				var weather = entry["weather"] as JsonObject;
				var alerts = new List<RoadAlert>();
				if (entry["alerts"] is JsonArray list)
				{
					foreach (var alert in list.OfType<JsonObject>())
					{
						alerts.Add(new RoadAlert(alert["event"]?.GetValue<string>() ?? "", (int)(number(alert["event_level"]) ?? 0), alert["sender_name"]?.GetValue<string>() ?? ""));
					}
				}
				readings.Add(new RoadReading(
					points[index].Key,
					(long?)number(entry["dt"]) ?? points[index].Time,
					(int)(number(road?["state"]) ?? 0),
					kelvinToCelsius(number(road?["temp"])),
					kelvinToCelsius(number(weather?["temp"])),
					number(weather?["precipitation_intensity"]),
					number(weather?["wind_speed"]),
					alerts));
			}
			return readings;
		}

		/// <summary>The unused point this entry answers: the nearest by coord (within 0.01 degrees), ties (the same place at two times) broken by dt. -1 when none.</summary>
		private static int findPoint(JsonObject entry, int position, IReadOnlyList<RoadPoint> points, bool[] used)
		{
			if (entry["coord"] is not JsonArray coord || coord.Count < 2 || number(coord[0]) is not { } lon || number(coord[1]) is not { } lat)
			{
				return position < points.Count && !used[position] ? position : -1;
			}
			var dt = number(entry["dt"]);
			var best = -1;
			var bestScore = double.MaxValue;
			for (var p = 0; p < points.Count; p++)
			{
				if (used[p]) continue;
				var distance = Math.Max(Math.Abs(points[p].Latitude - lat), Math.Abs(points[p].Longitude - lon));
				if (distance > 0.01) continue;
				var score = distance * 1e6 + (dt == null ? 0 : Math.Abs(points[p].Time - dt.Value));
				if (score < bestScore) { bestScore = score; best = p; }
			}
			return best;
		}

		private static double? kelvinToCelsius(double? kelvin) => kelvin == null ? null : Math.Round(kelvin.Value - 273.15, 2);

		private static double? number(JsonNode? node) =>
			node is JsonValue value && value.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;

		private readonly IHttpClientFactory mHttpClients;
		private readonly MapWeatherOptions mOptions;
		private readonly ILogger mLogger;
	}
}
