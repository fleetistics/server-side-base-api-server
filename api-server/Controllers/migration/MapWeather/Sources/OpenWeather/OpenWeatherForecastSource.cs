using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace api_server.MapWeather
{
	/// <summary>
	/// OpenWeather One Call 3.0 (<c>GET {OneCallUrl}?lat&amp;lon&amp;units=metric&amp;exclude=alerts&amp;appid=KEY</c>). Alerts are excluded: they come from our own feeder.
	/// The key goes only into the query string and is never logged or put into an error: failures say the HTTP status or the exception type, never the URL.
	/// The answer is read defensively and trimmed to <see cref="MapWeatherForecastDto"/>: 48 hours, 8 days, 60 minutes.
	/// </summary>
	public sealed class OpenWeatherForecastSource : IWeatherForecastSource
	{
		public const int HoursKept = 48;
		public const int DaysKept = 8;
		public const int MinutesKept = 60;

		public OpenWeatherForecastSource(IHttpClientFactory httpClients, MapWeatherOptions options, OpenWeatherUpstreamLimiter limiter, ILogger<OpenWeatherForecastSource> logger)
		{
			mHttpClients = httpClients;
			mOptions = options;
			mLimiter = limiter;
			mLogger = logger;
		}

		public async Task<MapWeatherForecastDto> GetForecastAsync(double latitude, double longitude, CancellationToken cancellationToken)
		{
			var key = mOptions.ResolveOneCallApiKey()
				?? throw new WeatherUpstreamException($"No One Call API key: set the {MapWeatherOptions.OneCallApiKeyEnvironmentVariable} or {MapWeatherOptions.RoadRiskApiKeyEnvironmentVariable} environment variable.") { IsNotConfigured = true };
			var url = string.Create(CultureInfo.InvariantCulture,
				$"{mOptions.OpenWeather.OneCallUrl}?lat={latitude:0.####}&lon={longitude:0.####}&units=metric&exclude=alerts&appid={Uri.EscapeDataString(key)}");
			string text;
			try
			{
				using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, mOptions.UpstreamTimeoutSeconds)));
				// One Call is another host than the maps one, but the limiter is only a cap on our own concurrent requests to OpenWeather, so it is shared.
				using var slot = await mLimiter.EnterAsync(timeout.Token);
				var client = mHttpClients.CreateClient(OpenWeatherFieldSource.HttpClientName);
				using var response = await client.GetAsync(url, timeout.Token);
				if (response.StatusCode == HttpStatusCode.Unauthorized)
				{
					mLogger.LogWarning("OpenWeather One Call answered HTTP 401: the key's account has no One Call subscription, or the key is wrong");
					throw new WeatherForecastNotSubscribedException();
				}
				if (!response.IsSuccessStatusCode) throw new WeatherUpstreamException($"One Call answered HTTP {(int)response.StatusCode}.");
				text = await response.Content.ReadAsStringAsync(timeout.Token);
			}
			catch (WeatherUpstreamException)
			{
				throw;
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				throw new WeatherUpstreamException("One Call timed out.");
			}
			catch (Exception ex) when (ex is HttpRequestException or IOException)
			{
				// Only the kind: the text of an HTTP exception can carry the request URL, and so the key.
				throw new WeatherUpstreamException($"One Call could not be reached ({ex.GetType().Name}).");
			}

			try
			{
				return Parse(text);
			}
			catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
			{
				mLogger.LogWarning("One Call answer could not be read: {ExceptionType}", ex.GetType().Name);
				throw new WeatherUpstreamException("One Call sent an answer that could not be read.");
			}
		}

		/// <summary>The trimmed forecast of a One Call answer (metric units). Throws <see cref="JsonException"/> when it is not an object with a <c>current</c> part.</summary>
		public static MapWeatherForecastDto Parse(string json)
		{
			var root = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("Not an object.");
			var current = root["current"] as JsonObject ?? throw new JsonException("No current weather.");
			var dto = new MapWeatherForecastDto
			{
				Timezone = root["timezone"]?.GetValue<string>() ?? "",
				TimezoneOffsetSeconds = (int)(number(root["timezone_offset"]) ?? 0),
				Time = (long)(number(current["dt"]) ?? 0),
				Attribution = WeatherLayerDefinition.Attribution,
			};
			var (conditionId, icon, description) = condition(current);
			dto.Current = new MapWeatherForecastCurrentDto
			{
				Time = dto.Time,
				TemperatureC = number(current["temp"]),
				FeelsLikeC = number(current["feels_like"]),
				HumidityPercent = number(current["humidity"]),
				WindMs = number(current["wind_speed"]),
				GustMs = number(current["wind_gust"]),
				WindDirectionDeg = number(current["wind_deg"]),
				CloudsPercent = number(current["clouds"]),
				VisibilityM = number(current["visibility"]),
				UvIndex = number(current["uvi"]),
				ConditionId = conditionId,
				Icon = icon,
				Description = description,
			};
			if (root["minutely"] is JsonArray minutes)
			{
				var list = minutes.OfType<JsonObject>().Take(MinutesKept)
					.Select(m => new MapWeatherForecastMinuteDto { Time = (long)(number(m["dt"]) ?? 0), PrecipitationMmH = number(m["precipitation"]) ?? 0 }).ToList();
				if (list.Count > 0) dto.Minutely = list;
			}
			if (root["hourly"] is JsonArray hours)
			{
				foreach (var h in hours.OfType<JsonObject>().Take(HoursKept))
				{
					var (id, hourIcon, hourDescription) = condition(h);
					dto.Hourly.Add(new MapWeatherForecastHourDto
					{
						Time = (long)(number(h["dt"]) ?? 0),
						TemperatureC = number(h["temp"]),
						FeelsLikeC = number(h["feels_like"]),
						PrecipitationProbability = number(h["pop"]),
						RainMmH = number((h["rain"] as JsonObject)?["1h"]),
						SnowMmH = number((h["snow"] as JsonObject)?["1h"]),
						WindMs = number(h["wind_speed"]),
						GustMs = number(h["wind_gust"]),
						WindDirectionDeg = number(h["wind_deg"]),
						CloudsPercent = number(h["clouds"]),
						ConditionId = id,
						Icon = hourIcon,
						Description = hourDescription,
					});
				}
			}
			if (root["daily"] is JsonArray days)
			{
				foreach (var d in days.OfType<JsonObject>().Take(DaysKept))
				{
					var (id, dayIcon, _) = condition(d);
					var temperature = d["temp"] as JsonObject;
					dto.Daily.Add(new MapWeatherForecastDayDto
					{
						Time = (long)(number(d["dt"]) ?? 0),
						MinC = number(temperature?["min"]),
						MaxC = number(temperature?["max"]),
						PrecipitationProbability = number(d["pop"]),
						RainMm = number(d["rain"]),
						SnowMm = number(d["snow"]),
						WindMs = number(d["wind_speed"]),
						GustMs = number(d["wind_gust"]),
						WindDirectionDeg = number(d["wind_deg"]),
						Summary = d["summary"] is JsonValue summary && summary.TryGetValue<string>(out var s) ? s : null,
						ConditionId = id,
						Icon = dayIcon,
					});
				}
			}
			return dto;
		}

		private static (int? Id, string? Icon, string? Description) condition(JsonObject node)
		{
			if (node["weather"] is not JsonArray list || list.OfType<JsonObject>().FirstOrDefault() is not { } first) return (null, null, null);
			return (number(first["id"]) is { } id ? (int)id : null, text(first["icon"]), text(first["description"]));
		}

		private static string? text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var s) ? s : null;

		private static double? number(JsonNode? node) =>
			node is JsonValue value && value.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;

		private readonly IHttpClientFactory mHttpClients;
		private readonly MapWeatherOptions mOptions;
		private readonly OpenWeatherUpstreamLimiter mLimiter;
		private readonly ILogger mLogger;
	}
}
