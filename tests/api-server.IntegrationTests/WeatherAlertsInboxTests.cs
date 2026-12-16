using System.Net;
using System.Text;
using db_model.WeatherAlerts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>The anonymous OpenWeather inbox (WEATHER_ALERTS_HANDOFF.md 3.1) and the seeded weather alert tables, against a real PostgreSQL.</summary>
[Collection(ApiCollection.Name)]
public sealed class WeatherAlertsInboxTests : IAsyncLifetime
{
    private const string Secret = "inbox-secret-for-tests";
    private readonly ApiFixture _fixture;

    public WeatherAlertsInboxTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private HttpClient ClientWithToken(string? token) =>
        _fixture.WithWebHostBuilder(b =>
        {
            if (token != null) b.UseSetting("WeatherAlerts:OpenWeatherInboxToken", token);
        }).CreateClient();

    private static StringContent Json(string body) => new(body, new UTF8Encoding(false), "application/json");

    private Task<List<WeatherAlertInbox>> InboxAsync() => _fixture.QueryDbAsync(db => db.Set<WeatherAlertInbox>().OrderBy(i => i.Id).ToListAsync());

    [Fact]
    public async Task ABodyWithTheRightTokenIsStoredUnchangedAndAnsweredAtOnce()
    {
        using var client = ClientWithToken(Secret);
        // Odd spacing, a newline and non-ASCII text must survive exactly.
        const string body = "{ \"alert\": {\"id\": \"a-1\" },\n  \"description\": [{\"headline\": \"Orage violent à Zürich\"}] }  ";

        var response = await client.PostAsync($"/api/weather-alerts/openweather/{Secret}", Json(body));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = await InboxAsync();
        rows.Count.ShouldBe(1);
        rows[0].Body.ShouldBe(body);
        rows[0].SourceId.ShouldBe(WeatherAlertInboxSource.Direct);
        rows[0].ProcessedDate.ShouldBeNull();
        rows[0].ReceivedDate.ShouldBeGreaterThan(DateTime.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task TheRelayHeaderMarksTheSource()
    {
        using var client = ClientWithToken(Secret);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/weather-alerts/openweather/{Secret}") { Content = Json("{}") };
        request.Headers.Add("X-Weather-Alerts-Source", "relay");

        (await client.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await InboxAsync()).Single().SourceId.ShouldBe(WeatherAlertInboxSource.Relay);
    }

    [Theory]
    [InlineData("wrong-token")]
    [InlineData("inbox-secret-for-test")]
    [InlineData("INBOX-SECRET-FOR-TESTS")]
    public async Task AWrongTokenIsA404AndStoresNothing(string token)
    {
        using var client = ClientWithToken(Secret);

        var response = await client.PostAsync($"/api/weather-alerts/openweather/{token}", Json("{\"alert\":{\"id\":\"x\"}}"));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await InboxAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task WithoutAConfiguredSecretTheEndpointIs404EvenForAnEmptyOrGuessedToken()
    {
        using var client = ClientWithToken(null);

        (await client.PostAsync("/api/weather-alerts/openweather/anything", Json("{}"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PostAsync("/api/weather-alerts/openweather/%20", Json("{}"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await InboxAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task ABodyOverTheLimitIsRefusedAndNothingIsStored()
    {
        using var client = ClientWithToken(Secret);
        var big = new string('x', 256 * 1024 + 1);

        var response = await client.PostAsync($"/api/weather-alerts/openweather/{Secret}", Json(big));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await InboxAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task ABodyExactlyAtTheLimitIsAccepted()
    {
        using var client = ClientWithToken(Secret);
        var body = new string('x', 256 * 1024);

        (await client.PostAsync($"/api/weather-alerts/openweather/{Secret}", Json(body))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await InboxAsync()).Single().Body.Length.ShouldBe(256 * 1024);
    }

    [Fact]
    public async Task AnEmptyBodyIsABadRequest()
    {
        using var client = ClientWithToken(Secret);

        (await client.PostAsync($"/api/weather-alerts/openweather/{Secret}", Json(""))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await InboxAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task TheRefsAndEventTypesAreSeeded()
    {
        var counts = await _fixture.QueryDbAsync(async db => new[]
        {
            await db.Set<WeatherAlertProvider>().CountAsync(),
            await db.Set<WeatherAlertCategory>().CountAsync(),
            await db.Set<WeatherAlertCertainty>().CountAsync(),
            await db.Set<WeatherAlertResponse>().CountAsync(),
            await db.Set<WeatherAlertSeverity>().CountAsync(),
            await db.Set<WeatherAlertStatus>().CountAsync(),
            await db.Set<WeatherAlertMessageType>().CountAsync(),
            await db.Set<WeatherAlertUrgency>().CountAsync(),
            await db.Set<WeatherAlertLevel>().CountAsync(),
            await db.Set<WeatherAlertEndReason>().CountAsync(),
            await db.Set<WeatherAlertDeviceLeftReason>().CountAsync(),
            await db.Set<WeatherAlertEventKind>().CountAsync(),
        });
        counts.ShouldBe([4, 12, 5, 9, 5, 5, 5, 5, 6, 5, 4, 23]);

        var types = await _fixture.QueryDbAsync(db => db.Set<WeatherAlertEventType>().ToListAsync());
        types.Count.ShouldBe(WeatherAlertEventTypeSeed.Rows.Count);
        types.Single(t => t.ProviderId == WeatherAlertProvider.Nws && t.Name == "Tornado Warning").EventKindId.ShouldBe(WeatherAlertEventKind.Tornado);
        // The name compares case-insensitively (the shared collation), so this finds the same row.
        types.Count(t => t.ProviderId == WeatherAlertProvider.Nws).ShouldBe(111);
        var lower = await _fixture.QueryDbAsync(db => db.Set<WeatherAlertEventType>().SingleAsync(t => t.ProviderId == WeatherAlertProvider.Nws && t.Name == "tornado warning"));
        lower.DefaultLevelId.ShouldBe(WeatherAlertLevel.Warning);
    }

    [Fact]
    public void TheSeedNamesAreUniquePerProviderIgnoringCase()
    {
        WeatherAlertEventTypeSeed.Rows
            .GroupBy(r => (r.ProviderId, r.Name.ToLowerInvariant()))
            .Where(g => g.Count() > 1)
            .ShouldBeEmpty();
        WeatherAlertEventTypeSeed.Rows.Select(r => r.Id).Distinct().Count().ShouldBe(WeatherAlertEventTypeSeed.Rows.Count);
    }
}
