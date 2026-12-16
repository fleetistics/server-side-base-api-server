using System.Net;
using System.Text;
using System.Text.Json;
using api_server.MapWeather;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>The Road Risk client against a fake HTTP handler (no network): the request it sends and how it reads the answer.</summary>
public sealed class OpenWeatherRoadRiskSourceTests
{
    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static MapWeatherOptions Options(string? key = MapWeatherTestKit.FakeRoadKey)
    {
        // The environment variable wins over the setting: a developer's own key must never reach a test.
        Environment.SetEnvironmentVariable(MapWeatherOptions.RoadRiskApiKeyEnvironmentVariable, null);
        return new MapWeatherOptions { OpenWeather = { RoadRiskApiKey = key } };
    }

    private static OpenWeatherRoadRiskSource Source(FakeHttpHandler handler, MapWeatherOptions options) =>
        new(new Factory(handler), options, NullLogger<OpenWeatherRoadRiskSource>.Instance);

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static readonly RoadPoint[] Points = [new(7, 41.88, -87.63, 1792584000), new(9, 43.65, -79.38, 1792584000)];

    [Fact]
    public async Task TheRequestIsAPostWithTheTrackInTheBodyAndTheKeyOnlyInTheQuery()
    {
        var handler = new FakeHttpHandler(_ => Json("[]"));

        await Source(handler, Options()).GetAsync(Points, CancellationToken.None);

        handler.Urls.Single().ShouldBe($"https://api.openweathermap.org/data/2.5/roadrisk?appid={MapWeatherTestKit.FakeRoadKey}");
        var body = handler.Bodies.Single();
        body.ShouldNotContain(MapWeatherTestKit.FakeRoadKey);
        using var json = JsonDocument.Parse(body);
        var track = json.RootElement.GetProperty("track").EnumerateArray().ToList();
        track.Count.ShouldBe(2);
        track[0].GetProperty("lat").GetDouble().ShouldBe(41.88);
        track[0].GetProperty("lon").GetDouble().ShouldBe(-87.63);
        track[0].GetProperty("dt").GetInt64().ShouldBe(1792584000);
    }

    [Fact]
    public async Task EntriesWithoutACoordFallBackToTheirPosition_KelvinBecomesCelsius_AndAlertsAreRead()
    {
        var handler = new FakeHttpHandler(_ => Json("""
            [
              {"dt":1792584100,"weather":{"temp":275.4,"wind_speed":5.5,"wind_deg":200,"precipitation_intensity":0.4,"dew_point":270},
               "road":{"state":16,"temp":270.15},"alerts":[{"sender_name":"NWS","event":"Black ice","event_level":3}]},
              {"weather":{"temp":280},"road":{"state":0},"alerts":[]}
            ]
            """));

        var readings = await Source(handler, Options()).GetAsync(Points, CancellationToken.None);

        readings.Count.ShouldBe(2);
        var first = readings[0];
        first.Key.ShouldBe(7);
        first.Time.ShouldBe(1792584100);
        first.RoadState.ShouldBe(16);
        first.RoadTempC.ShouldBe(-3.0);
        first.AirTempC.ShouldBe(2.25);
        first.WindMs.ShouldBe(5.5);
        first.PrecipitationMmH.ShouldBe(0.4);
        first.Alerts.ShouldBe([new RoadAlert("Black ice", 3, "NWS")]);
        var second = readings[1];
        second.Key.ShouldBe(9);
        second.Time.ShouldBe(1792584000);   // no dt in the entry: the time asked
        second.RoadState.ShouldBe(0);
        second.RoadTempC.ShouldBeNull();
        second.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public void AnswersInAnotherOrderAreMatchedByCoordAndTime_NotByPosition()
    {
        // The shape and the shuffled order are what the real service answered on 16 Dec 2026 (values shortened): Toronto came back before Chicago,
        // and the same two places at two times came back grouped by place.
        RoadPoint[] points = [new(1, 41.8781, -87.6298, 1000), new(2, 43.6532, -79.3832, 1000), new(3, 41.8781, -87.6298, 500), new(4, 43.6532, -79.3832, 500)];
        const string answer = """
            [
              {"dt":500,"coord":[-79.3832,43.6532],"weather":{"temp":282.83,"wind_speed":5.14,"wind_deg":220,"precipitation_intensity":0,"dew_point":277.63},"alerts":[],"road":{"state":0,"temp":287.9}},
              {"dt":1000,"coord":[-87.6298,41.8781],"weather":{"temp":271.2,"wind_speed":3.13,"wind_deg":220,"precipitation_intensity":0,"dew_point":264.64},"alerts":[],"road":{"state":0,"temp":276.28}},
              {"dt":500,"coord":[-87.6298,41.8781],"weather":{"temp":282.74,"wind_speed":2.24},"alerts":[],"road":{"state":0,"temp":286.98}},
              {"dt":1000,"coord":[-79.3832,43.6532],"weather":{"temp":274.7,"wind_speed":2.24},"alerts":[],"road":{"state":0,"temp":277.2}}
            ]
            """;

        var readings = OpenWeatherRoadRiskSource.Parse(answer, points).ToDictionary(r => r.Key);

        readings.Count.ShouldBe(4);
        readings[1].AirTempC.ShouldBe(-1.95);   // Chicago now
        readings[1].RoadTempC.ShouldBe(3.13);
        readings[2].AirTempC.ShouldBe(1.55);    // Toronto now
        readings[3].AirTempC.ShouldBe(9.59);    // Chicago, earlier
        readings[4].AirTempC.ShouldBe(9.68);    // Toronto, earlier
        readings[4].RoadTempC.ShouldBe(14.75);
    }

    [Fact]
    public void AnEntryForAPlaceThatWasNotAskedIsDropped_AndAPointWithoutAnEntryHasNoReading()
    {
        RoadPoint[] points = [new(1, 41.8781, -87.6298, 1000), new(2, 43.6532, -79.3832, 1000)];
        const string answer = """[{"dt":1000,"coord":[10.0,10.0],"weather":{"temp":280},"road":{"state":0,"temp":281}},{"dt":1000,"coord":[-79.3832,43.6532],"weather":{"temp":274.7},"road":{"state":0,"temp":277.2}}]""";

        var readings = OpenWeatherRoadRiskSource.Parse(answer, points);

        readings.Single().Key.ShouldBe(2);
    }

    [Fact]
    public async Task AnHttpErrorIsAProviderFailure_WithoutTheKeyOrTheUrlInTheMessage()
    {
        var handler = new FakeHttpHandler(_ => Json("{}", HttpStatusCode.InternalServerError));

        var ex = await Should.ThrowAsync<WeatherUpstreamException>(() => Source(handler, Options()).GetAsync(Points, CancellationToken.None));

        ex.Message.ShouldContain("500");
        ex.Message.ShouldNotContain(MapWeatherTestKit.FakeRoadKey);
        ex.IsNotConfigured.ShouldBeFalse();
    }

    [Fact]
    public async Task ANetworkErrorMessageNeverCarriesTheKey()
    {
        // A real HttpRequestException can quote the request URL, and so the key; ours says only the kind.
        var handler = new FakeHttpHandler(request => throw new HttpRequestException($"No such host: {request.RequestUri}"));

        var ex = await Should.ThrowAsync<WeatherUpstreamException>(() => Source(handler, Options()).GetAsync(Points, CancellationToken.None));

        ex.Message.ShouldNotContain(MapWeatherTestKit.FakeRoadKey);
        ex.Message.ShouldNotContain("openweathermap");
    }

    [Fact]
    public async Task AnAnswerThatIsNotAListIsAProviderFailure()
    {
        var handler = new FakeHttpHandler(_ => Json("\"hello\""));

        await Should.ThrowAsync<WeatherUpstreamException>(() => Source(handler, Options()).GetAsync(Points, CancellationToken.None));
    }

    [Fact]
    public async Task WithoutAKeyNothingIsSent()
    {
        var handler = new FakeHttpHandler(_ => Json("[]"));

        var ex = await Should.ThrowAsync<WeatherUpstreamException>(() => Source(handler, Options(key: null)).GetAsync(Points, CancellationToken.None));

        ex.IsNotConfigured.ShouldBeTrue();
        ex.Message.ShouldContain(MapWeatherOptions.RoadRiskApiKeyEnvironmentVariable);
        handler.Urls.ShouldBeEmpty();
    }
}
