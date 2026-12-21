using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace api_server.IntegrationTests.MapWeather;

/// <summary>GET /api/map-weather/layers and the MapWeather:Enabled switch (spec sections 4.1, 4.2 and 9.1).</summary>
[Collection(ApiCollection.Name)]
public sealed class MapWeatherLayersApiTests : IAsyncLifetime
{
    private readonly ApiFixture _fixture;

    public MapWeatherLayersApiTests(ApiFixture fixture) => _fixture = fixture;

    public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task WithoutToken_EveryEndpointReturns401()
    {
        using var host = MapWeatherTestKit.Host(_fixture);
        var client = host.CreateClient();

        foreach (var url in new[] { "/api/map-weather/layers", "/api/map-weather/fields/owm3.temperature/0", "/api/map-weather/radar/latest",
                     "/api/map-weather/radar/frames", "/api/map-weather/forecast?lat=1&lon=1", "/api/map-weather/radar/0/0/0/0.png", "/api/map-weather/road" })
        {
            (await client.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized, url);
        }
    }

    [Fact]
    public async Task Layers_AreTheVersionOneListInTheOrderOfTheDropdown()
    {
        using var host = MapWeatherTestKit.Host(_fixture);
        var client = await AuthenticatedAsync(host);

        var response = await client.GetAsync("/api/map-weather/layers");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.ToString().ShouldBeOneOf("private, max-age=300", "max-age=300, private");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("Enabled").GetBoolean().ShouldBeTrue();
        var layers = json.RootElement.GetProperty("Layers").EnumerateArray().ToList();
        layers.Select(l => (l.GetProperty("Key").GetString(), l.GetProperty("Name").GetString(), l.GetProperty("Kind").GetString())).ToList().ShouldBe(
        [
            ("owm3.radar", "Radar", "tiles"),
            ("owm3.precipitation", "Accumulated Precipitation", "field"),
            ("owm3.precipitation_intensity", "Precipitation Intensity", "field"),
            ("owm3.snow_depth", "Depth of Snow", "field"),
            ("owm3.temperature", "Temperature", "field"),
            ("owm.road", "Road Conditions", "vehicles"),
            ("owm3.wind_speed", "Wind Speed", "field"),
            ("owm3.wind_direction", "Wind Direction", "field"),
            ("owm3.clouds", "Clouds", "field"),
        ]);
        layers.ShouldAllBe(l => l.GetProperty("Provider").GetString() == "openweather" && l.GetProperty("ColorStops").GetArrayLength() > 0
            && !string.IsNullOrEmpty(l.GetProperty("Attribution").GetString()));

        layers.Select(l => l.GetProperty("Tier").GetString()).ToList().ShouldBe(["free", "pro", "pro", "pro", "pro", "pro", "pro", "pro", "pro"]);
        var clouds = layers[8];
        clouds.GetProperty("Quantity").GetString().ShouldBe("cloud-cover");
        clouds.GetProperty("Opacity").GetDouble().ShouldBe(0.42);
        clouds.GetProperty("Field").GetProperty("Variable").GetString().ShouldBe("scalar");

        var radar = layers[0];
        radar.GetProperty("Quantity").GetString().ShouldBe("radar-reflectivity");
        radar.GetProperty("Tiles").GetProperty("TileUrl").GetString().ShouldBe("/api/map-weather/radar/{time}/{z}/{x}/{y}.png");
        radar.GetProperty("Tiles").GetProperty("LatestUrl").GetString().ShouldBe("/api/map-weather/radar/latest");
        radar.GetProperty("Tiles").GetProperty("FramesUrl").GetString().ShouldBe("/api/map-weather/radar/frames");
        radar.GetProperty("Time").GetProperty("StepSeconds").GetInt32().ShouldBe(600);
        radar.GetProperty("Time").GetProperty("BackSeconds").GetInt32().ShouldBe(7200);
        radar.TryGetProperty("Field", out _).ShouldBeFalse();

        var intensity = layers[2];
        intensity.GetProperty("Quantity").GetString().ShouldBe("precipitation-rate");
        intensity.GetProperty("Field").GetProperty("Variable").GetString().ShouldBe("scalar");
        intensity.GetProperty("Time").GetProperty("StepSeconds").GetInt32().ShouldBe(3600);
        intensity.GetProperty("Time").GetProperty("BackSeconds").GetInt32().ShouldBe(30 * 86400);
        intensity.GetProperty("Time").GetProperty("AheadSeconds").GetInt32().ShouldBe(7 * 86400);

        layers[5].GetProperty("Vehicles").GetProperty("Url").GetString().ShouldBe("/api/map-weather/road");
        layers[5].GetProperty("Vehicles").GetProperty("RefreshSeconds").GetInt32().ShouldBe(300);
        layers[6].GetProperty("Field").GetProperty("Variable").GetString().ShouldBe("wind-speed");
        layers[7].GetProperty("Field").GetProperty("Variable").GetString().ShouldBe("wind-direction");

        // A colour stop is the pair [value, colour].
        var stop = layers[4].GetProperty("ColorStops")[0];
        stop[0].GetDouble().ShouldBe(-40);
        stop[1].GetString().ShouldStartWith("rgb");
    }

    [Fact]
    public async Task WhenDisabled_TheListIsEmptyAndEveryDataEndpointReturns404()
    {
        using var host = MapWeatherTestKit.Host(_fixture, enabled: false);
        var client = await AuthenticatedAsync(host);

        var response = await client.GetAsync("/api/map-weather/layers");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("Enabled").GetBoolean().ShouldBeFalse();
        json.RootElement.GetProperty("Layers").GetArrayLength().ShouldBe(0);

        var hour = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 3600 * 3600;
        foreach (var url in new[] { $"/api/map-weather/fields/owm3.temperature/{hour}", "/api/map-weather/radar/latest",
                     "/api/map-weather/radar/frames", "/api/map-weather/forecast?lat=1&lon=1", "/api/map-weather/radar/0/0/0/0.png", "/api/map-weather/road" })
        {
            var data = await client.GetAsync(url);
            data.StatusCode.ShouldBe(HttpStatusCode.NotFound, url);
            (await data.Content.ReadAsStringAsync()).ShouldContain("MapWeatherOff", customMessage: url);
        }
    }

    [Fact]
    public void TheOpenApiDocumentDescribesTheFiveEndpoints()
    {
        using var host = MapWeatherTestKit.Host(_fixture);

        var document = host.Services.GetRequiredService<Swashbuckle.AspNetCore.Swagger.ISwaggerProvider>().GetSwagger("v1");

        var paths = document.Paths.Keys.Where(p => p.StartsWith("/api/map-weather/")).Order().ToList();
        paths.ShouldBe(
        [
            "/api/map-weather/fields/{key}/{hour}",
            "/api/map-weather/forecast",
            "/api/map-weather/layers",
            "/api/map-weather/places",
            "/api/map-weather/places/{id}",
            "/api/map-weather/radar/{time}/{z}/{x}/{y}.png",
            "/api/map-weather/radar/frames",
            "/api/map-weather/radar/latest",
            "/api/map-weather/road",
        ]);
    }

    internal async Task<HttpClient> AuthenticatedAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        var (token, _) = await _fixture.LoginAsync(client);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
