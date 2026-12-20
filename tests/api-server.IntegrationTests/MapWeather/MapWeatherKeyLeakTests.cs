using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using api_server.MapWeather;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>
/// Spec section 9.5: the provider keys never reach a log line, an error body, a response header or a trace. The keys are recognisable fakes; each test first proves
/// the key WAS sent to the (fake) provider, so that "not found anywhere else" means something.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MapWeatherKeyLeakTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public MapWeatherKeyLeakTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static long CurrentHour => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 3600 * 3600;
    private static long CurrentFrame => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 600 * 600;

    [Fact]
    public async Task NoLogLineErrorBodyOrHeaderHoldsTheKeys_WhateverTheProviderDoes()
    {
        // The provider: a frame that works, one that answers 500, one whose connection throws an exception that QUOTES the url, radar and road that fail.
        var handler = new FakeHttpHandler(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url.Contains("/precipitation/")) return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("upstream says: " + url) };
            if (url.Contains("/snow_depth/")) throw new HttpRequestException($"The connection to {url} failed");
            if (url.Contains("/radars/")) return new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent(url) };
            if (url.Contains("roadrisk")) return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent(url) };
            if (url.Contains("lat=41")) return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("One Call: " + url) };
            if (url.Contains("onecall")) throw new HttpRequestException($"The connection to {url} failed");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(MapWeatherTestKit.Jpeg(1)) };
        });
        var logs = new LogCapture();
        using var host = MapWeatherTestKit.Host(_fixture, services =>
            services.AddHttpClient(OpenWeatherFieldSource.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler), logs: logs);
        var client = await AuthenticatedAsync(host);
        var companyId = await CreateCompanyWithADeviceAsync();
        var road = await CompanyClientAsync(host, companyId);

        var bodies = new List<string>();
        var headers = new List<string>();
        async Task Hit(HttpClient c, string url)
        {
            var response = await c.GetAsync(url);
            bodies.Add(await response.Content.ReadAsStringAsync());
            headers.AddRange(response.Headers.Select(h => $"{h.Key}: {string.Join(",", h.Value)}"));
            headers.AddRange(response.Content.Headers.Select(h => $"{h.Key}: {string.Join(",", h.Value)}"));
        }
        await Hit(client, $"/api/map-weather/fields/owm3.temperature/{CurrentHour}");          // works
        await Hit(client, $"/api/map-weather/fields/owm3.precipitation/{CurrentHour}");        // HTTP 500
        await Hit(client, $"/api/map-weather/fields/owm3.snow_depth/{CurrentHour}");           // exception that quotes the url
        await Hit(client, "/api/map-weather/radar/latest");                                    // radar fails
        await Hit(client, $"/api/map-weather/radar/{CurrentFrame}/7/68/42.png");
        await Hit(road, "/api/map-weather/road");                                              // road fails
        await Hit(client, "/api/map-weather/layers");
        await Hit(road, "/api/map-weather/forecast?lat=41.9&lon=-87.6");                      // One Call refuses the key (HTTP 401 that quotes the url)
        await Hit(road, "/api/map-weather/forecast?lat=43.65&lon=-79.38");                     // One Call connection exception that quotes the url

        // The control: the keys really were sent to the provider, in the query string, and the failures were really logged.
        handler.Urls.ShouldContain(u => u.Contains("appid=" + MapWeatherTestKit.FakeMapsKey));
        handler.Urls.ShouldContain(u => u.Contains("roadrisk") && u.Contains("appid=" + MapWeatherTestKit.FakeRoadKey));
        // One Call uses the Road Risk key (user decision 18 Dec) and asks for no alerts.
        handler.Urls.ShouldContain(u => u.Contains("/3.0/onecall") && u.Contains("exclude=alerts") && u.Contains("appid=" + MapWeatherTestKit.FakeRoadKey));
        handler.Urls.ShouldNotContain(u => u.Contains("onecall") && u.Contains(MapWeatherTestKit.FakeMapsKey));
        logs.Lines.ShouldContain(l => l.Contains("OpenWeather frame"));
        logs.Lines.ShouldContain(l => l.Contains("One Call answered HTTP 401"));
        logs.Lines.ShouldContain(l => l.Contains("Weather forecast for"));
        logs.Lines.ShouldContain(l => l.Contains("Road conditions: a batch failed"));

        foreach (var key in new[] { MapWeatherTestKit.FakeMapsKey, MapWeatherTestKit.FakeRoadKey })
        {
            logs.Lines.ShouldAllBe(l => !l.Contains(key), $"a log line holds {key}");
            bodies.ShouldAllBe(b => !b.Contains(key), $"a response body holds {key}");
            headers.ShouldAllBe(h => !h.Contains(key), $"a response header holds {key}");
        }
        // The provider's own error text (which quotes its URL) must not be passed on either.
        bodies.ShouldAllBe(b => !b.Contains("appid"));
        logs.Lines.ShouldAllBe(l => !l.Contains("appid="));
    }

    [Fact]
    public async Task TheStartupLogSaysWhichKeysAreMissingAndNeverShowsAKey()
    {
        var logs = new LogCapture();
        using var host = MapWeatherTestKit.Host(_fixture, logs: logs, roadKey: null);
        host.CreateClient();   // starts the host

        var line = logs.Lines.Single(l => l.Contains("Map weather:"));
        line.ShouldContain("Road Risk key MISSING");
        line.ShouldContain("One Call (forecast) key MISSING");
        line.ShouldContain("Maps key from the MapWeather:OpenWeather setting");
        line.ShouldNotContain(MapWeatherTestKit.FakeMapsKey);
    }

    [Fact]
    public async Task TheOpenTelemetryHttpInstrumentationOfProgramCsDoesNotRecordTheKeyInTheUrl()
    {
        // A real HTTP server on this machine stands in for OpenWeather; the app's own tracing set-up (Program.cs) records what it records.
        using var listener = new HttpListener();
        var port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var served = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await listener.GetContextAsync(); } catch (Exception) { return; }
                var bytes = MapWeatherTestKit.Jpeg(5);
                context.Response.ContentType = "image/jpeg";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        });

        var activities = new CapturingProcessor();
        using var host = MapWeatherTestKit.Host(_fixture, services => services.ConfigureOpenTelemetryTracerProvider(b => b.AddProcessor(activities)),
            settings: new() { ["MapWeather:OpenWeather:FramesBaseUrl"] = $"http://127.0.0.1:{port}/gfs025" });
        var client = await AuthenticatedAsync(host);

        var response = await client.GetAsync($"/api/map-weather/fields/owm3.temperature/{CurrentHour}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        host.Services.GetRequiredService<OpenTelemetry.Trace.TracerProvider>().ForceFlush();
        listener.Stop();

        // The control: the outgoing call WAS traced (its url is there, without the secret part).
        var tags = activities.Tags;
        tags.ShouldContain(t => t.Contains("/gfs025/temperature/"), "the outgoing HTTP call was not traced, so this test proves nothing");
        tags.ShouldAllBe(t => !t.Contains(MapWeatherTestKit.FakeMapsKey), "a trace tag holds the key");
    }

    private sealed class CapturingProcessor : BaseProcessor<Activity>
    {
        private readonly List<string> _tags = [];
        public IReadOnlyList<string> Tags { get { lock (_tags) return [.. _tags]; } }

        public override void OnEnd(Activity data)
        {
            lock (_tags)
            {
                _tags.Add($"displayName={data.DisplayName}");
                foreach (var tag in data.TagObjects) _tags.Add($"{tag.Key}={tag.Value}");
            }
        }
    }

    private static int FreePort()
    {
        var socket = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        return port;
    }

    private async Task<HttpClient> AuthenticatedAsync(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        var (token, _) = await _fixture.LoginAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private Task<int> CreateCompanyWithADeviceAsync() =>
        _fixture.QueryDbAsync(async db =>
        {
            var company = new db_model.Companies.Company { Name = "Leak " + Guid.NewGuid().ToString("N")[..6], KindId = db_model.Companies.CompanyKind.Account, StatusId = db_model.Companies.CompanyStatus.Active };
            db.Add(company);
            await db.SaveChangesAsync();
            var device = new db_model.Gps.GpsDevice
            {
                CompanyId = company.Id, ProviderId = db_model.Gps.GpsDeviceProvider.Geotab, StatusId = db_model.Gps.GpsDeviceStatus.Active, SerialNumber = Guid.NewGuid().ToString("N"), Name = "Truck",
            };
            db.Add(device);
            await db.SaveChangesAsync();
            db.Add(new db_model.Map.GpsDeviceMapState
            {
                GpsDeviceId = device.Id, CompanyId = company.Id, Location = new NetTopologySuite.Geometries.Point(-87.6, 41.8),
                StatusId = db_model.Map.GpsDeviceMapStatus.Visible, ActivityStatusId = db_model.Map.GpsDeviceActivityStatus.Idle,
            });
            await db.SaveChangesAsync();
            return company.Id;
        });

    /// <summary>A client whose token names <paramref name="companyId"/> and whose user belongs to it.</summary>
    private async Task<HttpClient> CompanyClientAsync(WebApplicationFactory<Program> host, int companyId)
    {
        var client = host.CreateClient();
        var (token, sessionId) = await _fixture.LoginAsync(client);
        await _fixture.QueryDbAsync(db => db.Set<db_model.UserManagement.User>().Where(u => u.Id == _fixture.TestUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CompanyId, companyId)));
        var tokens = host.Services.GetRequiredService<api_server.Auth.TokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(_fixture.TestUserId.ToString(), sessionId, companyId));
        return client;
    }
}
