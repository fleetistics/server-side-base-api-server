using api_server.MapWeather;
using Microsoft.Extensions.Logging.Abstractions;

namespace api_server.IntegrationTests.MapWeather
{
    /// <summary>
    /// The rules of the radar endpoints, ported from MF5's WeatherRadarControllerTests: validation of the tile address, the 2-hour age limit and the failure mapping.
    /// MF5 tested its controller directly; here the rules live in <see cref="WeatherRadarService"/> and the HTTP side is in <see cref="WeatherRadarApiTests"/>.
    /// </summary>
    public class WeatherRadarServiceTests
    {
        private static (WeatherRadarService Service, FakeRadarPictureSource Source, FixedTime Time) build(Action<MapWeatherOptions>? configure = null)
        {
            var source = new FakeRadarPictureSource();
            var time = new FixedTime(Frames.Now);
            var options = new MapWeatherOptions();
            configure?.Invoke(options);
            var tiles = new OpenWeatherRadarTileSource(source, options, time, NullLogger<OpenWeatherRadarTileSource>.Instance);
            return (new WeatherRadarService(tiles, time, NullLogger<WeatherRadarService>.Instance), source, time);
        }

        private static Task<WeatherRadarResult<byte[]>> getTile(WeatherRadarService service, string time, string z, string x, string y) =>
            service.GetTileAsync(time, z, x, y, CancellationToken.None);

        // ── latest ───────────────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task LatestIsTheNewestPublishedFrame()
        {
            var (service, source, _) = build();
            source.Add(Frames.At(2), 0, 0, 0, TestPictures.With());

            var result = await service.GetLatestAsync(CancellationToken.None);

            Assert.Equal(WeatherRadarOutcome.Done, result.Outcome);
            Assert.Equal(Frames.At(2), result.Value);
        }

        [Fact]
        public async Task LatestIsNoFrameWhenNothingIsPublished()
        {
            var (service, _, _) = build();

            Assert.Equal(WeatherRadarOutcome.NoFrame, (await service.GetLatestAsync(CancellationToken.None)).Outcome);
        }

        [Fact]
        public async Task LatestIsNoFrameWhenTheNewestFrameIsTooOldToServe()
        {
            // the tile source looks back 3 hours, but tiles are only served for the last 2: such a frame would be useless to the portal
            var (service, source, _) = build();
            source.Add(Frames.At(12), 0, 0, 0, TestPictures.With());   // 10:00 = 2 h 07 min back

            Assert.Equal(WeatherRadarOutcome.NoFrame, (await service.GetLatestAsync(CancellationToken.None)).Outcome);

            var (other, otherSource, _) = build();
            otherSource.Add(Frames.At(11), 0, 0, 0, TestPictures.With());   // 10:10: the oldest still served
            Assert.Equal(WeatherRadarOutcome.Done, (await other.GetLatestAsync(CancellationToken.None)).Outcome);
        }

        [Fact]
        public async Task LatestIsProviderFailedWhenTheUpstreamFails()
        {
            var (service, source, _) = build();
            source.Failure = new RadarUpstreamException("HTTP 500");

            Assert.Equal(WeatherRadarOutcome.ProviderFailed, (await service.GetLatestAsync(CancellationToken.None)).Outcome);
        }

        [Fact]
        public async Task AMissingKeyIsNotConfigured()
        {
            var (service, source, _) = build();
            source.Failure = new RadarUpstreamException("No API key") { IsNotConfigured = true };

            Assert.Equal(WeatherRadarOutcome.NotConfigured, (await service.GetLatestAsync(CancellationToken.None)).Outcome);
            Assert.Equal(WeatherRadarOutcome.NotConfigured, (await getTile(service, Frames.Newest.ToString(), "7", "68", "42")).Outcome);
        }

        // ── tile: validation ─────────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData("abc", "7", "68", "42", WeatherRadarOutcome.NotNumbers)]
        [InlineData("1792584000", "seven", "68", "42", WeatherRadarOutcome.NotNumbers)]
        [InlineData("1792584000", "7", "6.8", "42", WeatherRadarOutcome.NotNumbers)]
        [InlineData("1792584000", "7", "68", "", WeatherRadarOutcome.NotNumbers)]
        [InlineData("1792584000", "7", "99999999999", "42", WeatherRadarOutcome.NotNumbers)]   // overflows
        [InlineData("1792584000", "7", "-1", "42", WeatherRadarOutcome.NotNumbers)]
        [InlineData("1792584000", "7", "68", "-1", WeatherRadarOutcome.NotNumbers)]
        [InlineData("1792584001", "7", "68", "42", WeatherRadarOutcome.BadStep)]               // not a multiple of 600
        [InlineData("1792584600", "7", "68", "42", WeatherRadarOutcome.BadAge)]                // the 12:10 frame: after the clock (12:07:30)
        [InlineData("1792576200", "7", "68", "42", WeatherRadarOutcome.BadAge)]                // 09:50, 2 h 17 min back
        [InlineData("0", "7", "68", "42", WeatherRadarOutcome.BadAge)]
        [InlineData("1792584000", "13", "68", "42", WeatherRadarOutcome.BadZoom)]              // zoom above 12
        [InlineData("1792584000", "-1", "0", "0", WeatherRadarOutcome.NotNumbers)]
        [InlineData("1792584000", "0", "1", "0", WeatherRadarOutcome.BadTile)]                 // x, y must be below 2^z
        [InlineData("1792584000", "0", "0", "1", WeatherRadarOutcome.BadTile)]
        [InlineData("1792584000", "7", "128", "42", WeatherRadarOutcome.BadTile)]
        [InlineData("1792584000", "7", "68", "128", WeatherRadarOutcome.BadTile)]
        [InlineData("1792584000", "12", "4096", "0", WeatherRadarOutcome.BadTile)]
        public async Task ABadTileAddressIsRefusedAndNothingIsFetched(string time, string z, string x, string y, WeatherRadarOutcome expected)
        {
            // sanity of the table: the frame 1792584000 really is the 12:00 frame of the test clock
            Assert.Equal(1792584000, Frames.Newest);
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With());

            var result = await getTile(service, time, z, x, y);

            Assert.Equal(expected, result.Outcome);
            Assert.Empty(source.Calls);
        }

        [Theory]
        [InlineData(0, 0, 0, 0)]
        [InlineData(0, 7, 68, 42)]
        [InlineData(1, 12, 4095, 4095)]
        [InlineData(11, 1, 1, 1)]          // 10:10, the oldest frame still within 2 hours of 12:07:30
        public async Task AGoodTileAddressIsA256PixelPng(int stepsBack, int z, int x, int y)
        {
            var (service, source, _) = build();
            source.Add(Frames.At(stepsBack), 2, 8, 5, TestPictures.With((1034, 532, 26)));

            var result = await getTile(service, Frames.At(stepsBack).ToString(), z.ToString(), x.ToString(), y.ToString());

            Assert.Equal(WeatherRadarOutcome.Done, result.Outcome);
            var image = Png.Decode(result.Value!);
            Assert.Equal((256, 256), (image.Width, image.Height));
        }

        [Fact]
        public async Task TheTileHoldsTheEchoAtTheRightPlace()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With((1034, 532, 26)));

            var result = await getTile(service, Frames.Newest.ToString(), "7", "68", "42");

            Png.AssertColor(Png.Pixel(Png.Decode(result.Value!), 10, 20), 220, 220, 30, 255);
        }

        [Fact]
        public async Task AMissingPictureIsATransparentTileNotAnError()
        {
            var (service, _, _) = build();   // the upstream has nothing

            var result = await getTile(service, Frames.Newest.ToString(), "7", "68", "42");

            Assert.Equal(WeatherRadarOutcome.Done, result.Outcome);
            Assert.Empty(Png.VisiblePixels(Png.Decode(result.Value!)));
        }

        [Fact]
        public async Task AnUpstreamFailureIsProviderFailedAndNeverAnImage()
        {
            var (service, source, _) = build();
            source.Failure = new RadarUpstreamException("HTTP 502");

            var result = await getTile(service, Frames.Newest.ToString(), "7", "68", "42");

            Assert.Equal(WeatherRadarOutcome.ProviderFailed, result.Outcome);
            Assert.Null(result.Value);
        }

        [Fact]
        public async Task TheAgeLimitIsMeasuredFromTheClockSoALaterRequestMayBeRefused()
        {
            var (service, source, time) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With());
            Assert.Equal(WeatherRadarOutcome.Done, (await getTile(service, Frames.Newest.ToString(), "7", "68", "42")).Outcome);

            time.Now = Frames.Now.AddHours(2).AddMinutes(1);   // the 12:00 frame is now older than two hours

            Assert.Equal(WeatherRadarOutcome.BadAge, (await getTile(service, Frames.Newest.ToString(), "7", "68", "42")).Outcome);
        }
    }
}
