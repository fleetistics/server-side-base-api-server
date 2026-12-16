using api_server.MapWeather;
using Microsoft.Extensions.Logging;
using System.Net;

namespace api_server.IntegrationTests.MapWeather
{
    /// <summary>The OpenWeather download, against a fake HTTP handler (no network).</summary>
    public class HttpRadarPictureSourceTests : IDisposable
    {
        private const string TestKey = "test-key-not-a-real-one";
        private const string Exif = "units=dBZ;data_min=1.0;data_max=54.0";

        // a key in the developer's environment would win over the test key: the tests of this class (which run one after the other) start without one
        private readonly string? mSavedEnvironmentKey = Environment.GetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable);

        public HttpRadarPictureSourceTests()
        {
            Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, null);
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, mSavedEnvironmentKey);
        }

        private sealed class FakeHandler : HttpMessageHandler
        {
            public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            public List<Uri> Requests { get; } = new();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(request.RequestUri!);
                return Respond(request, cancellationToken);
            }
        }

        private sealed class Factory : IHttpClientFactory
        {
            public Factory(HttpMessageHandler handler) { mHandler = handler; }
            public HttpClient CreateClient(string name) => new(mHandler, disposeHandler: false);
            private readonly HttpMessageHandler mHandler;
        }

        private sealed class ListLogger<T> : ILogger<T>
        {
            public List<string> Messages { get; } = new();
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                Messages.Add($"{logLevel}: {formatter(state, exception)} {exception}");
        }

        private static (HttpRadarPictureSource Source, FakeHandler Handler, ListLogger<HttpRadarPictureSource> Log) build(Action<MapWeatherOptions>? configure = null)
        {
            var handler = new FakeHandler();
            var log = new ListLogger<HttpRadarPictureSource>();
            var settings = new MapWeatherOptions { OpenWeather = { MapsApiKey = TestKey } };
            configure?.Invoke(settings);
            return (new HttpRadarPictureSource(new Factory(handler), settings, log), handler, log);
        }

        private static Task<RadarPicture?> get(HttpRadarPictureSource source, long frame = 1792584000, int level = 2, int col = 8, int row = 5) =>
            source.GetPictureAsync("nowcast", frame, level, col, row, CancellationToken.None);

        [Fact]
        public void TheAddressIsTheUtcTimeAndThePictureWithoutAnyQuery()
        {
            // 2026-10-21 12:00:00 UTC, level 2, picture 8/5
            Assert.Equal("https://maps.openweathermap.org/maps/3.0/radars/nowcast/2026/10/21/12/00/2/8/5.webp",
                HttpRadarPictureSource.BuildAddress(new MapWeatherOptions().OpenWeather.RadarBaseUrl, "nowcast", 1792584000, 2, 8, 5));
            // minutes and single digits are padded; a trailing slash on the base is harmless
            Assert.Equal("https://example.test/radars/nowcast/2026/03/04/05/10/0/0/0.webp",
                HttpRadarPictureSource.BuildAddress("https://example.test/radars/", "nowcast", new DateTimeOffset(2026, 3, 4, 5, 10, 0, TimeSpan.Zero).ToUnixTimeSeconds(), 0, 0, 0));
        }

        [Fact]
        public async Task ThePictureIsDownloadedDecodedAndTheKeyGoesInTheQueryString()
        {
            var (source, handler, log) = build();
            var bytes = TestPictures.Webp(Exif, (4, 6, 255));
            handler.Respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });

            var picture = await get(source);

            Assert.NotNull(picture);
            Assert.Equal((1.0, 54.0), (picture.Min, picture.Max));
            Assert.Equal(255, picture.Pixels[6 * RadarPicture.Side + 4]);
            var request = Assert.Single(handler.Requests);
            Assert.Equal("/maps/3.0/radars/nowcast/2026/10/21/12/00/2/8/5.webp", request.AbsolutePath);
            Assert.Equal($"?appid={TestKey}", request.Query);
            Assert.Empty(log.Messages);
        }

        [Fact]
        public async Task A404IsNoPicture()
        {
            var (source, _, log) = build();   // the handler answers 404 by default

            Assert.Null(await get(source));
            Assert.Empty(log.Messages);
        }

        [Theory]
        [InlineData(HttpStatusCode.InternalServerError)]
        [InlineData(HttpStatusCode.Unauthorized)]
        [InlineData(HttpStatusCode.TooManyRequests)]
        [InlineData(HttpStatusCode.BadGateway)]
        public async Task AnyOtherHttpErrorThrowsAndTheMessageHasTheAddressButNotTheKey(HttpStatusCode status)
        {
            var (source, handler, _) = build();
            handler.Respond = (_, _) => Task.FromResult(new HttpResponseMessage(status));

            var ex = await Assert.ThrowsAsync<RadarUpstreamException>(() => get(source));

            Assert.Contains(((int)status).ToString(), ex.Message);
            Assert.Contains("/nowcast/2026/10/21/12/00/2/8/5.webp", ex.Message);
            Assert.DoesNotContain(TestKey, ex.ToString());
            Assert.DoesNotContain("appid", ex.ToString());
        }

        [Fact]
        public async Task ANetworkErrorThrowsWithoutTheKey()
        {
            var (source, handler, _) = build();
            handler.Respond = (request, _) => throw new HttpRequestException("connection refused for " + request.RequestUri!.GetLeftPart(UriPartial.Path));

            var ex = await Assert.ThrowsAsync<RadarUpstreamException>(() => get(source));

            Assert.DoesNotContain(TestKey, ex.Message);
            Assert.DoesNotContain("appid", ex.Message);
        }

        [Fact]
        public async Task ASlowUpstreamTimesOutAndThrows()
        {
            var (source, handler, _) = build(s => s.UpstreamTimeoutSeconds = 1);
            handler.Respond = async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), token);
                return new HttpResponseMessage(HttpStatusCode.OK);
            };

            var ex = await Assert.ThrowsAsync<RadarUpstreamException>(() => get(source));

            Assert.Contains("timed out", ex.Message);
            Assert.DoesNotContain(TestKey, ex.Message);
        }

        [Fact]
        public async Task TheCallersCancellationIsNotATimeout()
        {
            var (source, handler, _) = build();
            using var cancel = new CancellationTokenSource();
            handler.Respond = async (_, token) =>
            {
                cancel.Cancel();
                await Task.Delay(TimeSpan.FromSeconds(30), token);
                return new HttpResponseMessage(HttpStatusCode.OK);
            };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.GetPictureAsync("nowcast", 1792584000, 0, 0, 0, cancel.Token));
        }

        [Fact]
        public async Task APictureThatCannotBeUsedIsNoPictureAndALoggedWarningWithoutTheKey()
        {
            var (source, handler, log) = build();
            handler.Respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(TestPictures.Webp("no range here")) });

            Assert.Null(await get(source));

            var warning = Assert.Single(log.Messages);
            Assert.StartsWith("Warning:", warning);
            Assert.Contains("/nowcast/2026/10/21/12/00/2/8/5.webp", warning);
            Assert.Contains("data_min", warning);
            Assert.DoesNotContain(TestKey, warning);
            Assert.DoesNotContain("appid", warning);
        }

        [Fact]
        public async Task NotAnImageIsNoPictureAndALoggedWarning()
        {
            var (source, handler, log) = build();
            handler.Respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>" + Exif + "</html>") });

            Assert.Null(await get(source));
            Assert.Single(log.Messages);
        }

        [Fact]
        public async Task WithoutAKeyNothingIsSent()
        {
            var saved = Environment.GetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable);
            Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, null);
            try
            {
                var (source, handler, _) = build(s => s.OpenWeather.MapsApiKey = null);

                var ex = await Assert.ThrowsAsync<RadarUpstreamException>(() => get(source));

                Assert.Contains(MapWeatherOptions.MapsApiKeyEnvironmentVariable, ex.Message);
                Assert.Empty(handler.Requests);
            }
            finally
            {
                Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, saved);
            }
        }

        [Fact]
        public void TheEnvironmentVariableWinsOverTheConfiguredKeyAndBlankMeansNone()
        {
            var saved = Environment.GetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable);
            try
            {
                Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, "  from-environment  ");
                Assert.Equal("from-environment", new MapWeatherOptions { OpenWeather = { MapsApiKey = "from-file" } }.ResolveMapsApiKey());

                Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, "   ");
                Assert.Equal("from-file", new MapWeatherOptions { OpenWeather = { MapsApiKey = " from-file " } }.ResolveMapsApiKey());

                Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, null);
                Assert.Null(new MapWeatherOptions().ResolveMapsApiKey());
                Assert.Null(new MapWeatherOptions { OpenWeather = { MapsApiKey = "  " } }.ResolveMapsApiKey());
            }
            finally
            {
                Environment.SetEnvironmentVariable(MapWeatherOptions.MapsApiKeyEnvironmentVariable, saved);
            }
        }

        [Fact]
        public void TheDefaultsAreAsSpecified()
        {
            var settings = new MapWeatherOptions();
            Assert.Equal("https://maps.openweathermap.org/maps/3.0/radars", settings.OpenWeather.RadarBaseUrl);
            Assert.Equal(24, settings.RadarMaxCachedPictures);
            Assert.Equal(30, settings.RadarTileCacheMinutes);
            Assert.Equal(6, settings.UpstreamConcurrency);
            Assert.Equal(15, settings.UpstreamTimeoutSeconds);
            Assert.Equal("OPENWEATHER_MAPS_API_KEY", MapWeatherOptions.MapsApiKeyEnvironmentVariable);
            Assert.Equal("MapWeather", MapWeatherOptions.SectionName);
        }
    }
}
