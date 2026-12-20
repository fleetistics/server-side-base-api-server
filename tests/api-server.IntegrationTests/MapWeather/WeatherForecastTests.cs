using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using api_server.MapWeather;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>A forecast source that answers from a function, counts and remembers every call, and can fail or wait.</summary>
internal sealed class FakeForecastSource : IWeatherForecastSource
{
    private readonly object _lock = new();
    public List<(double Lat, double Lon)> Requests { get; } = [];
    public int Calls { get { lock (_lock) return Requests.Count; } }
    /// <summary>When set, every call throws it.</summary>
    public Exception? Failure { get; set; }
    /// <summary>When set, every call waits for it first.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public async Task<MapWeatherForecastDto> GetForecastAsync(double latitude, double longitude, CancellationToken cancellationToken)
    {
        lock (_lock) Requests.Add((latitude, longitude));
        if (Gate != null) await Gate.Task;
        if (Failure != null) throw Failure;
        return new MapWeatherForecastDto
        {
            Timezone = "America/Chicago",
            Time = 1_800_000_000,
            Attribution = "Weather data © OpenWeather",
            Current = new MapWeatherForecastCurrentDto { Time = 1_800_000_000, TemperatureC = latitude, WindMs = 3.5, ConditionId = 800, Icon = "01d" },
            Hourly = [new MapWeatherForecastHourDto { Time = 1_800_003_600, TemperatureC = longitude }],
        };
    }
}

/// <summary>The One Call client against a fake HTTP handler (no network): the request it sends, how it trims and converts the answer, and how it fails.</summary>
public sealed class OpenWeatherForecastSourceTests
{
    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static MapWeatherOptions Options(string? oneCallKey = null, string? roadKey = MapWeatherTestKit.FakeRoadKey)
    {
        // The environment variables win over the settings: a developer's own keys must never reach a test.
        Environment.SetEnvironmentVariable(MapWeatherOptions.RoadRiskApiKeyEnvironmentVariable, null);
        Environment.SetEnvironmentVariable(MapWeatherOptions.OneCallApiKeyEnvironmentVariable, null);
        return new MapWeatherOptions { OpenWeather = { RoadRiskApiKey = roadKey, OneCallApiKey = oneCallKey } };
    }

    private static OpenWeatherForecastSource Source(FakeHttpHandler handler, MapWeatherOptions options) =>
        new(new Factory(handler), options, new OpenWeatherUpstreamLimiter(options), NullLogger<OpenWeatherForecastSource>.Instance);

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>One Call 3.0 answer with 60 minutes, 60 hours and 8 days (the shape the provider documents).</summary>
    private static string Answer(int minutes = 60, int hours = 60, int days = 8)
    {
        var root = new JsonObject
        {
            ["lat"] = 41.88, ["lon"] = -87.63, ["timezone"] = "America/Chicago", ["timezone_offset"] = -21600,
            ["current"] = new JsonObject
            {
                ["dt"] = 1_800_000_000, ["temp"] = -1.95, ["feels_like"] = -6.1, ["humidity"] = 71, ["uvi"] = 0.3, ["clouds"] = 90, ["visibility"] = 10000,
                ["wind_speed"] = 3.13, ["wind_gust"] = 6.7, ["wind_deg"] = 220,
                ["weather"] = new JsonArray(new JsonObject { ["id"] = 600, ["main"] = "Snow", ["description"] = "light snow", ["icon"] = "13d" }),
            },
            ["minutely"] = new JsonArray(Enumerable.Range(0, minutes).Select(i => (JsonNode)new JsonObject { ["dt"] = 1_800_000_000 + i * 60, ["precipitation"] = i * 0.1 }).ToArray()),
            ["hourly"] = new JsonArray(Enumerable.Range(0, hours).Select(i => (JsonNode)new JsonObject
            {
                ["dt"] = 1_800_000_000 + i * 3600, ["temp"] = i, ["feels_like"] = i - 2, ["pop"] = 0.4, ["wind_speed"] = 4.0, ["wind_gust"] = 8.0, ["wind_deg"] = 180, ["clouds"] = 40,
                ["rain"] = new JsonObject { ["1h"] = 0.5 }, ["snow"] = new JsonObject { ["1h"] = 0.25 },
                ["weather"] = new JsonArray(new JsonObject { ["id"] = 500, ["description"] = "light rain", ["icon"] = "10d" }),
            }).ToArray()),
            ["daily"] = new JsonArray(Enumerable.Range(0, days).Select(i => (JsonNode)new JsonObject
            {
                ["dt"] = 1_800_000_000 + i * 86400, ["summary"] = "Expect snow", ["temp"] = new JsonObject { ["min"] = -5, ["max"] = 2 }, ["pop"] = 0.8, ["rain"] = 1.5, ["snow"] = 2.5,
                ["wind_speed"] = 5.0, ["wind_gust"] = 9.0, ["wind_deg"] = 200,
                ["weather"] = new JsonArray(new JsonObject { ["id"] = 601, ["icon"] = "13d" }),
            }).ToArray()),
        };
        return root.ToJsonString();
    }

    [Fact]
    public async Task TheRequestAsksForMetricWithoutAlerts_AndTheKeyIsOnlyInTheQuery()
    {
        var handler = new FakeHttpHandler(_ => Json(Answer()));

        await Source(handler, Options()).GetForecastAsync(41.88, -87.63, CancellationToken.None);

        var url = handler.Urls.Single();
        url.ShouldBe($"https://api.openweathermap.org/data/3.0/onecall?lat=41.88&lon=-87.63&units=metric&exclude=alerts&appid={MapWeatherTestKit.FakeRoadKey}");
    }

    [Fact]
    public void OneCallUsesTheRoadRiskKeyUnlessAnExplicitOneCallKeyIsSet()
    {
        // (The environment variables win over the settings for both, as for every key; this checks only which key it is.)
        Options().ResolveOneCallApiKey().ShouldBe(MapWeatherTestKit.FakeRoadKey);
        Options(oneCallKey: "explicit-setting").ResolveOneCallApiKey().ShouldBe("explicit-setting");
        Options(roadKey: null).ResolveOneCallApiKey().ShouldBeNull();
        Options(oneCallKey: "explicit-setting", roadKey: null).ResolveOneCallApiKey().ShouldBe("explicit-setting");
    }

    [Fact]
    public async Task TheAnswerIsTrimmedTo60Minutes48Hours8Days_InMetricUnits()
    {
        var handler = new FakeHttpHandler(_ => Json(Answer(minutes: 60, hours: 60, days: 8)));

        var forecast = await Source(handler, Options()).GetForecastAsync(41.88, -87.63, CancellationToken.None);

        forecast.Hourly.Count.ShouldBe(48);
        forecast.Daily.Count.ShouldBe(8);
        forecast.Minutely!.Count.ShouldBe(60);
        forecast.Timezone.ShouldBe("America/Chicago");
        forecast.TimezoneOffsetSeconds.ShouldBe(-21600);
        forecast.Time.ShouldBe(1_800_000_000);
        forecast.Attribution.ShouldNotBeNullOrEmpty();
        var now = forecast.Current;
        now.TemperatureC.ShouldBe(-1.95);
        now.FeelsLikeC.ShouldBe(-6.1);
        now.HumidityPercent.ShouldBe(71);
        now.WindMs.ShouldBe(3.13);
        now.GustMs.ShouldBe(6.7);
        now.WindDirectionDeg.ShouldBe(220);
        now.CloudsPercent.ShouldBe(90);
        now.VisibilityM.ShouldBe(10000);
        now.UvIndex.ShouldBe(0.3);
        now.ConditionId.ShouldBe(600);
        now.Icon.ShouldBe("13d");
        now.Description.ShouldBe("light snow");
        var hour = forecast.Hourly[3];
        hour.Time.ShouldBe(1_800_000_000 + 3 * 3600);
        hour.TemperatureC.ShouldBe(3);
        hour.PrecipitationProbability.ShouldBe(0.4);
        hour.RainMmH.ShouldBe(0.5);
        hour.SnowMmH.ShouldBe(0.25);
        hour.ConditionId.ShouldBe(500);
        var day = forecast.Daily[1];
        day.MinC.ShouldBe(-5);
        day.MaxC.ShouldBe(2);
        day.RainMm.ShouldBe(1.5);
        day.SnowMm.ShouldBe(2.5);
        day.Summary.ShouldBe("Expect snow");
        day.ConditionId.ShouldBe(601);
        forecast.Minutely![5].PrecipitationMmH.ShouldBe(0.5, 1e-9);
    }

    [Fact]
    public async Task APlaceWithoutMinuteDataHasNoMinutelyList_AndMissingValuesStayNull()
    {
        var handler = new FakeHttpHandler(_ => Json("""{"timezone":"Europe/Kyiv","timezone_offset":7200,"current":{"dt":1800000000,"temp":3.5},"hourly":[{"dt":1800003600}],"daily":[]}"""));

        var forecast = await Source(handler, Options()).GetForecastAsync(50.45, 30.52, CancellationToken.None);

        forecast.Minutely.ShouldBeNull();
        forecast.Current.TemperatureC.ShouldBe(3.5);
        forecast.Current.WindMs.ShouldBeNull();
        forecast.Current.ConditionId.ShouldBeNull();
        forecast.Hourly.Single().TemperatureC.ShouldBeNull();
        forecast.Daily.ShouldBeEmpty();
    }

    [Fact]
    public async Task HttpErrorsAreProviderFailures_AndA401IsNotSubscribed_WithoutTheKeyOrTheUrlInTheMessage()
    {
        var failing = new FakeHttpHandler(_ => Json("{}", HttpStatusCode.InternalServerError));
        var ex = await Should.ThrowAsync<WeatherUpstreamException>(() => Source(failing, Options()).GetForecastAsync(1, 1, CancellationToken.None));
        ex.ShouldNotBeOfType<WeatherForecastNotSubscribedException>();
        ex.Message.ShouldContain("500");
        ex.Message.ShouldNotContain(MapWeatherTestKit.FakeRoadKey);

        var refused = new FakeHttpHandler(_ => Json("""{"cod":401,"message":"Please note that using One Call 3.0 requires a separate subscription"}""", HttpStatusCode.Unauthorized));
        var notSubscribed = await Should.ThrowAsync<WeatherForecastNotSubscribedException>(() => Source(refused, Options()).GetForecastAsync(1, 1, CancellationToken.None));
        notSubscribed.Message.ShouldNotContain(MapWeatherTestKit.FakeRoadKey);
        notSubscribed.Message.ShouldNotContain("openweathermap");
    }

    [Fact]
    public async Task ANetworkErrorMessageNeverCarriesTheKey_AndAnUnreadableAnswerIsAFailure()
    {
        var network = new FakeHttpHandler(request => throw new HttpRequestException($"No such host: {request.RequestUri}"));
        var ex = await Should.ThrowAsync<WeatherUpstreamException>(() => Source(network, Options()).GetForecastAsync(1, 1, CancellationToken.None));
        ex.Message.ShouldNotContain(MapWeatherTestKit.FakeRoadKey);
        ex.Message.ShouldNotContain("openweathermap");

        foreach (var body in new[] { "\"hello\"", "[]", "{\"timezone\":\"x\"}", "not json" })
        {
            var odd = new FakeHttpHandler(_ => Json(body));
            await Should.ThrowAsync<WeatherUpstreamException>(() => Source(odd, Options()).GetForecastAsync(1, 1, CancellationToken.None), body);
        }
    }

    [Fact]
    public async Task WithoutAKeyNothingIsSent()
    {
        var handler = new FakeHttpHandler(_ => Json(Answer()));

        var ex = await Should.ThrowAsync<WeatherUpstreamException>(() => Source(handler, Options(roadKey: null)).GetForecastAsync(1, 1, CancellationToken.None));

        ex.IsNotConfigured.ShouldBeTrue();
        handler.Urls.ShouldBeEmpty();
    }
}

/// <summary>The forecast cache: the 0.05 degree grid, 10 minutes, single flight and the 60 s failure memory. Fake source, fake clock.</summary>
public sealed class WeatherForecastCacheTests
{
    private static (WeatherForecastCache Cache, FakeForecastSource Source, FixedTime Time) Build(string? key = MapWeatherTestKit.FakeRoadKey)
    {
        Environment.SetEnvironmentVariable(MapWeatherOptions.RoadRiskApiKeyEnvironmentVariable, null);
        Environment.SetEnvironmentVariable(MapWeatherOptions.OneCallApiKeyEnvironmentVariable, null);
        var source = new FakeForecastSource();
        var time = new FixedTime(new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc));
        var options = new MapWeatherOptions { OpenWeather = { RoadRiskApiKey = key } };
        return (new WeatherForecastCache(source, options, time, NullLogger<WeatherForecastCache>.Instance), source, time);
    }

    [Theory]
    [InlineData(41.8781, 41.9)]
    [InlineData(41.8749, 41.85)]
    [InlineData(-87.6298, -87.65)]
    [InlineData(-87.6, -87.6)]
    [InlineData(0.024, 0)]
    [InlineData(0.026, 0.05)]
    public void PlacesAreRoundedToTheFiveHundredthsOfADegree(double degrees, double expected)
    {
        var (cache, _, _) = Build();

        cache.Round(degrees).ShouldBe(expected, 1e-9);
    }

    [Fact]
    public async Task NearbyPlacesShareOneProviderCall_AndTheSourceIsAskedAboutTheRoundedPlace()
    {
        var (cache, source, _) = Build();

        var first = await cache.GetAsync(41.8781, -87.6298, CancellationToken.None);
        var second = await cache.GetAsync(41.9, -87.65, CancellationToken.None);
        await cache.GetAsync(41.95, -87.65, CancellationToken.None);   // the next cell north

        first.Outcome.ShouldBe(WeatherForecastOutcome.Done);
        second.Value.ShouldBeSameAs(first.Value);
        source.Calls.ShouldBe(2);
        source.Requests[0].ShouldBe((41.9, -87.65));   // never the exact position of a vehicle
    }

    [Fact]
    public async Task TheAnswerIsKeptTenMinutesAndThenAskedAgain()
    {
        var (cache, source, time) = Build();
        await cache.GetAsync(41.9, -87.65, CancellationToken.None);

        time.Now = time.Now.AddMinutes(9).AddSeconds(59);
        await cache.GetAsync(41.9, -87.65, CancellationToken.None);
        source.Calls.ShouldBe(1);

        time.Now = time.Now.AddSeconds(2);
        await cache.GetAsync(41.9, -87.65, CancellationToken.None);
        source.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task ConcurrentRequestsForTheSamePlaceShareOneCall_AndACancelledCallerDoesNotCancelIt()
    {
        var (cache, source, _) = Build();
        source.Gate = new TaskCompletionSource();
        using var cancel = new CancellationTokenSource();

        var impatient = cache.GetAsync(41.9, -87.65, cancel.Token);
        var patient1 = cache.GetAsync(41.9, -87.65, CancellationToken.None);
        var patient2 = cache.GetAsync(41.91, -87.64, CancellationToken.None);
        await Task.Delay(50);
        cancel.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(() => impatient);
        source.Gate.SetResult();

        (await patient1).Outcome.ShouldBe(WeatherForecastOutcome.Done);
        (await patient2).Outcome.ShouldBe(WeatherForecastOutcome.Done);
        source.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task AFailureIsRememberedForAMinuteForEveryoneAndThenTriedAgain()
    {
        var (cache, source, time) = Build();
        source.Failure = new WeatherUpstreamException("One Call answered HTTP 500.");

        (await cache.GetAsync(41.9, -87.65, CancellationToken.None)).Outcome.ShouldBe(WeatherForecastOutcome.ProviderFailed);
        (await cache.GetAsync(41.9, -87.65, CancellationToken.None)).Outcome.ShouldBe(WeatherForecastOutcome.ProviderFailed);
        source.Calls.ShouldBe(1);

        source.Failure = null;
        time.Now = time.Now.AddSeconds(61);
        (await cache.GetAsync(41.9, -87.65, CancellationToken.None)).Outcome.ShouldBe(WeatherForecastOutcome.Done);
        source.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task ARefusedKeyIsNotSubscribed_AndAlsoRemembered()
    {
        var (cache, source, _) = Build();
        source.Failure = new WeatherForecastNotSubscribedException();

        (await cache.GetAsync(41.9, -87.65, CancellationToken.None)).Outcome.ShouldBe(WeatherForecastOutcome.NotSubscribed);
        (await cache.GetAsync(43.65, -79.4, CancellationToken.None)).Outcome.ShouldBe(WeatherForecastOutcome.NotSubscribed);   // another place: its own call
        (await cache.GetAsync(41.9, -87.65, CancellationToken.None)).Outcome.ShouldBe(WeatherForecastOutcome.NotSubscribed);
        source.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task WithoutAKeyTheSourceIsNeverAsked()
    {
        var (cache, source, _) = Build(key: null);

        (await cache.GetAsync(41.9, -87.65, CancellationToken.None)).Outcome.ShouldBe(WeatherForecastOutcome.NotConfigured);
        source.Calls.ShouldBe(0);
    }
}

