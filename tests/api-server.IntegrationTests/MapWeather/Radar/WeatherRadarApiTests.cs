using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using api_server.MapWeather;
using Microsoft.Extensions.DependencyInjection;

namespace api_server.IntegrationTests.MapWeather
{
    /// <summary>The radar endpoints over HTTP, against a fake tile source: routes, headers and status codes (spec section 4.4), and the wiring of the real source.</summary>
    [Collection(ApiCollection.Name)]
    public class WeatherRadarApiTests : IAsyncLifetime
    {
        private readonly ApiFixture _fixture;

        public WeatherRadarApiTests(ApiFixture fixture) => _fixture = fixture;

        public ValueTask InitializeAsync() => new(_fixture.ResetDatabaseAsync());
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class FakeTileSource : IWeatherTileSource
        {
            public long? Latest { get; set; }
            public Exception? Failure { get; set; }
            public int TileCalls { get; private set; }

            public Task<long?> GetLatestFrameAsync(CancellationToken cancellationToken) =>
                Failure != null ? Task.FromException<long?>(Failure) : Task.FromResult(Latest);

            public async Task<byte[]> RenderTileAsync(long frameTime, int z, int x, int y, CancellationToken cancellationToken)
            {
                TileCalls++;
                if (Failure != null) throw Failure;
                await Task.CompletedTask;
                return OpenWeatherRadarTileSource.TransparentTile;
            }
        }

        private static long Frame(int stepsBack = 0) => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 600 * 600 - stepsBack * 600L;

        private async Task<(HttpClient Client, FakeTileSource Tiles, IDisposable Host)> startAsync()
        {
            var tiles = new FakeTileSource();
            var host = MapWeatherTestKit.Host(_fixture, services => services.Replace<IWeatherTileSource>(tiles));
            var client = host.CreateClient();
            var (token, _) = await _fixture.LoginAsync(client);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (client, tiles, host);
        }

        [Fact]
        public async Task Latest_IsTheTimeAsPascalCaseJson_CacheableForAMinute()
        {
            var (client, tiles, host) = await startAsync();
            using var _ = host;
            tiles.Latest = Frame(2);

            var response = await client.GetAsync("/api/map-weather/radar/latest");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("max-age=60", response.Headers.CacheControl!.ToString());
            Assert.Contains("private", response.Headers.CacheControl!.ToString());
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(Frame(2), json.RootElement.GetProperty("Time").GetInt64());
        }

        [Fact]
        public async Task Latest_IsNotFoundWhenNoFrameIsPublished()
        {
            var (client, _, host) = await startAsync();
            using var _h = host;

            var response = await client.GetAsync("/api/map-weather/radar/latest");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Contains("RadarFrameNotFound", await response.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Tile_IsAPngThatMayBeCachedForAnHourAsImmutable_AndTheRouteTakesTheDotPng()
        {
            var (client, tiles, host) = await startAsync();
            using var _h = host;

            var response = await client.GetAsync($"/api/map-weather/radar/{Frame()}/7/68/42.png");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
            var cache = response.Headers.CacheControl!.ToString();
            Assert.Contains("max-age=3600", cache);
            Assert.Contains("immutable", cache);
            Assert.Contains("private", cache);
            Assert.Equal(OpenWeatherRadarTileSource.TransparentTile, await response.Content.ReadAsByteArrayAsync());
            Assert.Equal(1, tiles.TileCalls);
        }

        [Theory]
        [InlineData("1/7/68/42")]          // not a multiple of 600
        [InlineData("0/7/68/42")]          // far outside the last 2 hours
        [InlineData("FRAME/13/68/42")]     // zoom above 12
        [InlineData("FRAME/7/128/42")]     // x outside the grid
        [InlineData("FRAME/7/abc/42")]     // not a number
        public async Task Tile_ABadAddressIs400WithTheProblemCode(string address)
        {
            var (client, tiles, host) = await startAsync();
            using var _h = host;

            var response = await client.GetAsync($"/api/map-weather/radar/{address.Replace("FRAME", Frame().ToString())}.png");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("RadarTileInvalid", await response.Content.ReadAsStringAsync());
            Assert.Equal(0, tiles.TileCalls);
        }

        [Fact]
        public async Task AProviderFailureIs502_AndAMissingKeyIs503()
        {
            var (client, tiles, host) = await startAsync();
            using var _h = host;
            tiles.Failure = new RadarUpstreamException("HTTP 502");

            var tile = await client.GetAsync($"/api/map-weather/radar/{Frame()}/7/68/42.png");
            var latest = await client.GetAsync("/api/map-weather/radar/latest");

            Assert.Equal(HttpStatusCode.BadGateway, tile.StatusCode);
            Assert.Equal(HttpStatusCode.BadGateway, latest.StatusCode);
            Assert.NotEqual("image/png", tile.Content.Headers.ContentType?.MediaType);

            tiles.Failure = new RadarUpstreamException("No API key") { IsNotConfigured = true };
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/map-weather/radar/latest")).StatusCode);
        }

        [Fact]
        public void TheContainerBuildsTheRadarOverTheHttpSourceAsSingletons()
        {
            using var host = MapWeatherTestKit.Host(_fixture);

            var tiles = host.Services.GetRequiredService<IWeatherTileSource>();

            Assert.IsType<OpenWeatherRadarTileSource>(tiles);
            Assert.Same(tiles, host.Services.GetRequiredService<IWeatherTileSource>());
            Assert.IsType<HttpRadarPictureSource>(host.Services.GetRequiredService<IRadarPictureSource>());
        }

        [Fact]
        public void SettingsAreBoundFromTheMapWeatherSectionAndMissingOnesKeepTheirDefaults()
        {
            using var host = MapWeatherTestKit.Host(_fixture, settings: new Dictionary<string, string>
            {
                ["MapWeather:RadarMaxCachedPictures"] = "5",
                ["MapWeather:UpstreamConcurrency"] = "2",
            });

            var options = host.Services.GetRequiredService<MapWeatherOptions>();

            Assert.Equal(5, options.RadarMaxCachedPictures);
            Assert.Equal(2, options.UpstreamConcurrency);
            Assert.Equal(30, options.RadarTileCacheMinutes);
            Assert.Equal("https://maps.openweathermap.org/maps/3.0/radars", options.OpenWeather.RadarBaseUrl);
        }
    }
}
