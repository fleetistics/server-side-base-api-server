using api_server.MapWeather;
using Microsoft.Extensions.Logging.Abstractions;

namespace api_server.IntegrationTests.MapWeather
{
    public class OpenWeatherRadarTileSourceTests
    {
        // tile z=7 x=68 y=42 is read from the level-2 picture col 8 row 5: its top-left pixel is world pixel (17408, 10752), picture pixel (1024, 512)
        private const int X7 = 68, Y7 = 42;

        private static (OpenWeatherRadarTileSource Service, FakeRadarPictureSource Source, FixedTime Time) build(Action<MapWeatherOptions>? configure = null)
        {
            var source = new FakeRadarPictureSource();
            var time = new FixedTime(Frames.Now);
            var settings = new MapWeatherOptions();
            configure?.Invoke(settings);
            return (new OpenWeatherRadarTileSource(source, settings, time, NullLogger<OpenWeatherRadarTileSource>.Instance), source, time);
        }

        private static async Task<(int Width, int Height, byte[] Rgba)> render(OpenWeatherRadarTileSource service, int z, int x, int y, long? frame = null) =>
            Png.Decode(await service.RenderTileAsync(frame ?? Frames.Newest, z, x, y, CancellationToken.None));

        // ── the forecast edge ────────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData(0)]     // only the current frame
        [InlineData(1)]
        [InlineData(5)]
        [InlineData(6)]     // exactly the first probe
        [InlineData(34)]    // the real edge of 18 Dec: +340 min
        [InlineData(35)]
        [InlineData(100)]
        public async Task TheForecastEdgeIsTheNewestExistingFrameFoundByDoublingAndBisecting(int stepsAhead)
        {
            var (service, source, _) = build();
            source.AddForecastRange(Frames.Newest - 3600, Frames.Newest + stepsAhead * 600L);

            var edge = await service.GetForecastEdgeAsync(CancellationToken.None);

            Assert.Equal(Frames.Newest + stepsAhead * 600L, edge);
            // far fewer requests than a scan of every step
            Assert.InRange(source.Calls.Count, 1, 16);
            Assert.All(source.Calls, c => Assert.Equal("forecast", c.Model));
        }

        [Fact]
        public async Task TheForecastEdgeIsCappedAtTwentyFourHours()
        {
            var (service, source, _) = build();
            source.AddForecastRange(Frames.Newest, Frames.Newest + 200 * 600L);

            Assert.Equal(Frames.Newest + 144 * 600L, await service.GetForecastEdgeAsync(CancellationToken.None));
        }

        [Fact]
        public async Task ThereIsNoForecastEdgeWhenEvenTheCurrentFrameIsMissing()
        {
            var (service, _, _) = build();

            Assert.Null(await service.GetForecastEdgeAsync(CancellationToken.None));
        }

        [Fact]
        public async Task TheForecastEdgeIsRememberedForFiveMinutesAndThenLookedForAgain_AndConcurrentCallersShareOneSearch()
        {
            var (service, source, time) = build();
            source.AddForecastRange(Frames.Newest, Frames.Newest + 10 * 600L);

            var both = await Task.WhenAll(service.GetForecastEdgeAsync(CancellationToken.None), service.GetForecastEdgeAsync(CancellationToken.None));
            Assert.Equal(both[0], both[1]);
            var calls = source.Calls.Count;

            time.Now = Frames.Now.AddMinutes(4);
            source.AddForecastRange(Frames.Newest + 11 * 600L, Frames.Newest + 20 * 600L);   // a new model run published more
            Assert.Equal(Frames.Newest + 10 * 600L, await service.GetForecastEdgeAsync(CancellationToken.None));
            Assert.Equal(calls, source.Calls.Count);

            time.Now = Frames.Now.AddMinutes(6);
            Assert.Equal(Frames.Newest + 20 * 600L, await service.GetForecastEdgeAsync(CancellationToken.None));
        }

        [Fact]
        public async Task AFailingUpstreamFailsTheForecastEdgeAndIsNotRemembered()
        {
            var (service, source, _) = build();
            source.AddForecastRange(Frames.Newest, Frames.Newest + 3 * 600L);
            source.Failure = new RadarUpstreamException("HTTP 500");
            await Assert.ThrowsAsync<RadarUpstreamException>(() => service.GetForecastEdgeAsync(CancellationToken.None));

            source.Failure = null;

            Assert.Equal(Frames.Newest + 3 * 600L, await service.GetForecastEdgeAsync(CancellationToken.None));
        }

        [Fact]
        public async Task TheTileCacheKeyHoldsTheModel_SoTheSameTimeFromTheOtherModelIsNotServedFromIt()
        {
            var (service, source, _) = build();
            var frame = Frames.Newest;
            source.Add(frame, 2, 8, 5, TestPictures.With((1024, 512, 40)), "nowcast");
            source.Add(frame, 2, 8, 5, TestPictures.With((1024, 512, 20)), "forecast");

            var observed = Png.Decode(await service.RenderTileAsync("nowcast", frame, 7, X7, Y7, CancellationToken.None));
            var predicted = Png.Decode(await service.RenderTileAsync("forecast", frame, 7, X7, Y7, CancellationToken.None));
            var observedAgain = await service.RenderTileAsync("nowcast", frame, 7, X7, Y7, CancellationToken.None);

            Assert.NotEqual(observed.Rgba, predicted.Rgba);
            Assert.Equal(observed.Rgba, Png.Decode(observedAgain).Rgba);
            Assert.True(source.CallsToModel("nowcast") > 0 && source.CallsToModel("forecast") > 0);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RenderTileAsync("climate", frame, 7, X7, Y7, CancellationToken.None));
        }

        // ── the newest frame ─────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task TheLatestFrameIsTheCurrentTenMinutesWhenItsPictureExists()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 0, 0, 0, TestPictures.With());

            Assert.Equal(Frames.Newest, await service.GetLatestFrameAsync(CancellationToken.None));
            Assert.Equal(new[] { new FakeRadarPictureSource.Call(Frames.Newest, 0, 0, 0) }, source.Calls);
        }

        [Fact]
        public async Task TheLatestFrameStepsBackOverFramesThatAreNotPublishedYet()
        {
            var (service, source, _) = build();
            source.Add(Frames.At(3), 0, 0, 0, TestPictures.With());   // the three newest are missing
            source.Add(Frames.At(5), 0, 0, 0, TestPictures.With());

            var latest = await service.GetLatestFrameAsync(CancellationToken.None);

            Assert.Equal(Frames.At(3), latest);
            Assert.Equal(0, latest % 600);
            Assert.Equal(new[] { Frames.At(0), Frames.At(1), Frames.At(2), Frames.At(3) }, source.Calls.Select(c => c.Frame));
            Assert.All(source.Calls, c => Assert.Equal((0, 0, 0), (c.Level, c.Col, c.Row)));   // always the world picture
        }

        [Fact]
        public async Task TheLatestFrameLooksBackEighteenStepsAndIsNullWhenThereIsNone()
        {
            var (service, source, _) = build();

            Assert.Null(await service.GetLatestFrameAsync(CancellationToken.None));

            Assert.Equal(19, source.Calls.Count);   // now and 18 steps back = 3 hours
            Assert.Equal(Frames.At(18), source.Calls.Min(c => c.Frame));
        }

        [Fact]
        public async Task TheFrameThreeHoursBackIsStillFoundButNotOneFurther()
        {
            var (service, source, _) = build();
            source.Add(Frames.At(18), 0, 0, 0, TestPictures.With());
            Assert.Equal(Frames.At(18), await service.GetLatestFrameAsync(CancellationToken.None));

            var (other, otherSource, _) = build();
            otherSource.Add(Frames.At(19), 0, 0, 0, TestPictures.With());
            Assert.Null(await other.GetLatestFrameAsync(CancellationToken.None));
        }

        [Fact]
        public async Task TheLatestFrameIsRememberedForAMinute()
        {
            var (service, source, time) = build();
            source.Add(Frames.At(1), 0, 0, 0, TestPictures.With());
            Assert.Equal(Frames.At(1), await service.GetLatestFrameAsync(CancellationToken.None));
            var calls = source.Calls.Count;

            time.Now = time.Now.AddSeconds(59);
            Assert.Equal(Frames.At(1), await service.GetLatestFrameAsync(CancellationToken.None));
            Assert.Equal(calls, source.Calls.Count);

            // a minute later, and the newest frame has appeared meanwhile
            source.Add(Frames.At(0), 0, 0, 0, TestPictures.With());
            time.Now = time.Now.AddSeconds(2);
            Assert.Equal(Frames.At(0), await service.GetLatestFrameAsync(CancellationToken.None));
            Assert.True(source.Calls.Count > calls);
        }

        [Fact]
        public async Task AFailingUpstreamFailsTheLatestFrameAndIsNotRemembered()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 0, 0, 0, TestPictures.With());
            source.Failure = new RadarUpstreamException("HTTP 500");

            await Assert.ThrowsAsync<RadarUpstreamException>(() => service.GetLatestFrameAsync(CancellationToken.None));

            source.Failure = null;
            Assert.Equal(Frames.Newest, await service.GetLatestFrameAsync(CancellationToken.None));
        }

        // ── rendering ────────────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task ASourcePixelAppearsInTheRampColourAtTheRightPlaceOfTheTile()
        {
            var (service, source, _) = build();
            // picture pixel (1034, 532) = tile pixel (10, 20); value 26 = 26 dBZ = (220,220,30) opaque
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With((1024 + 10, 512 + 20, 26)));

            var tile = await render(service, 7, X7, Y7);

            Assert.Equal((256, 256), (tile.Width, tile.Height));
            Png.AssertColor(Png.Pixel(tile, 10, 20), 220, 220, 30, 255);
            Assert.Equal(new[] { (10, 20) }, Png.VisiblePixels(tile));
            // only the level-2 picture was needed
            Assert.Equal(new[] { new FakeRadarPictureSource.Call(Frames.Newest, 2, 8, 5) }, source.Calls);
        }

        [Fact]
        public async Task DifferentEchoStrengthsAreColouredByTheRangeOfTheirOwnPicture()
        {
            var (service, source, _) = build();
            // range 0..51: value p is p / 255 * 51 = p / 5 dBZ, so value 130 = 26 dBZ and value 120 = 24 dBZ
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With(0, 51, (1024 + 3, 512 + 3, 130), (1024 + 5, 512 + 3, 120)));

            var tile = await render(service, 7, X7, Y7);

            Png.AssertColor(Png.Pixel(tile, 3, 3), 220, 220, 30, 255);
            Png.AssertColor(Png.Pixel(tile, 5, 3), 117, 208, 89, 255);
        }

        [Fact]
        public async Task AMissingPictureIsATransparentTileNotAnError()
        {
            var (service, source, _) = build();   // nothing at any level

            var bytes = await service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);

            var tile = Png.Decode(bytes);
            Assert.Equal((256, 256), (tile.Width, tile.Height));
            Assert.Empty(Png.VisiblePixels(tile));
            Assert.Same(OpenWeatherRadarTileSource.TransparentTile, bytes);   // the shared one
            // it looked for the picture, then for the coarser ones that cover it
            Assert.Equal(new[] { (2, 8, 5), (1, 2, 1), (0, 0, 0) }, source.Calls.Select(c => (c.Level, c.Col, c.Row)));
        }

        [Fact]
        public async Task ATileWithNoEchoIsTheSharedTransparentTileEvenWhenThePictureExists()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With());

            Assert.Same(OpenWeatherRadarTileSource.TransparentTile, await service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None));
        }

        [Fact]
        public async Task WhereTheFinerPictureIsMissingTheCoarserLevelFillsIn()
        {
            var (service, source, _) = build();
            // no level-2 picture. The level-1 pixels are 4 times as big: level-1 pixel (4352 + 3, 2688 + 5) of the world = picture (2,1) pixel (259, 645)
            // covers level-2 world pixels x 17420..17423, y 10772..10775 = tile pixels x 12..15, y 20..23
            source.Add(Frames.Newest, 1, 2, 1, TestPictures.With((259, 645, 26)));

            var tile = await render(service, 7, X7, Y7);

            var visible = Png.VisiblePixels(tile);
            Assert.Equal(16, visible.Count);
            Assert.All(visible, p => Assert.True(p.X is >= 12 and <= 15 && p.Y is >= 20 and <= 23));
            Png.AssertColor(Png.Pixel(tile, 12, 20), 220, 220, 30, 255);
            Png.AssertColor(Png.Pixel(tile, 15, 23), 220, 220, 30, 255);
            // level 1 was enough: the world picture was not asked for
            Assert.DoesNotContain(source.Calls, c => c.Level == 0);
        }

        [Fact]
        public async Task TheWorldPictureIsTheLastResort()
        {
            var (service, source, _) = build();
            // level-0 pixel (1088, 672) of the world = level-2 world pixels x 17408..17423, y 10752..10767 = tile pixels 0..15, 0..15
            source.Add(Frames.Newest, 0, 0, 0, TestPictures.With((1088, 672, 24)));

            var tile = await render(service, 7, X7, Y7);

            Assert.Equal(256, Png.VisiblePixels(tile).Count);
            Png.AssertColor(Png.Pixel(tile, 0, 0), 117, 208, 89, 255);
            Png.AssertColor(Png.Pixel(tile, 15, 15), 117, 208, 89, 255);
            Assert.Equal(new[] { 2, 1, 0 }, source.Calls.Select(c => c.Level));
        }

        [Fact]
        public async Task ThePictureOfTheWantedLevelWinsOverTheCoarserOneWhereItHasNoEcho()
        {
            // like the web's sample(): the finest picture that EXISTS is used, even where it holds no echo
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With());
            source.Add(Frames.Newest, 1, 2, 1, TestPictures.Filled(26));

            var bytes = await service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);

            Assert.Same(OpenWeatherRadarTileSource.TransparentTile, bytes);
            Assert.Single(source.Calls);
        }

        [Fact]
        public async Task ZoomedInBetweenTwoSourcePixelsTheColoursAreInterpolatedOnPremultipliedValues()
        {
            var (service, source, _) = build();
            // zoom 8 = twice the finest native zoom: a tile pixel is half a source pixel. Tile (100, 100) is read from picture (6, 6);
            // source world pixel (12850, 12830) = picture pixel (562, 542) = tile pixels 99..102 across and 59..62 down, with weights .25 .75 .75 .25 per axis
            source.Add(Frames.Newest, 2, 6, 6, TestPictures.With((562, 542, 26)));

            var tile = await render(service, 8, 100, 100);

            var weights = new[] { 0.25, 0.75, 0.75, 0.25 };
            for (var j = 0; j < 4; j++)
                for (var i = 0; i < 4; i++)
                {
                    var pixel = Png.Pixel(tile, 99 + i, 59 + j);
                    // the colour stays the echo's own colour (a clear neighbour does not darken it), only the opacity fades
                    Png.AssertColor(pixel, 220, 220, 30, (int)Math.Round(255 * weights[i] * weights[j]));
                }
            Assert.Equal(16, Png.VisiblePixels(tile).Count);
        }

        [Fact]
        public async Task ZoomedInOnAPictureEdgeTheNeighbouringPictureTakesPart()
        {
            var (service, source, _) = build();
            // zoom 10, tile x=192 starts exactly at picture column 3; its first pixel centre lies .5625 source pixels left of source pixel 6144 (= picture (3, 1) pixel 0)
            // tile y=64 -> world rows from 16384 / 8 = 2048 = picture row 1; source row 2058 = picture pixel row 10, reached by tile row 87 with weight .5625
            source.Add(Frames.Newest, 2, 3, 1, TestPictures.With((0, 10, 26)));

            var tile = await render(service, 10, 192, 64);

            var edge = Png.Pixel(tile, 0, 87);
            Png.AssertColor(edge, 220, 220, 30, (int)Math.Round(255 * 0.5625 * 0.5625));
            Assert.Contains(source.Calls, c => c is { Level: 2, Col: 2 });   // the neighbour on the left was asked for (and has nothing)
            Assert.Contains(source.Calls, c => c is { Level: 2, Col: 3 });
        }

        [Fact]
        public async Task ZoomedOutAPixelAveragesTheSourcePixelsItCovers()
        {
            var (service, source, _) = build();
            // zoom 4 on level 1 (native zoom 5): a tile pixel covers 2 x 2 source pixels. Tile (5, 6) -> picture (1, 1), tile pixel (10, 20) = source world pixels x 2580..2581, y 3112..3113
            // = picture pixels x 532..533, y 1064..1065; one of the four is an echo -> a quarter of the opacity
            source.Add(Frames.Newest, 1, 1, 1, TestPictures.With((532, 1064, 26), (540, 1064, 26), (541, 1064, 26), (540, 1065, 26), (541, 1065, 26)));

            var tile = await render(service, 4, 5, 6);

            Png.AssertColor(Png.Pixel(tile, 10, 20), 220, 220, 30, 64);   // 255 / 4
            // tile pixel (14, 20) covers x 540..541, y 1064..1065: all four are echoes
            Png.AssertColor(Png.Pixel(tile, 14, 20), 220, 220, 30, 255);
            Assert.Equal(new[] { (10, 20), (14, 20) }, Png.VisiblePixels(tile).OrderBy(p => p.X));
        }

        [Fact]
        public async Task ZoomedOutFarEnoughTheAverageUsesAFourByFourSetOfSamples()
        {
            var (service, source, _) = build();
            // zoom 0 on level 0: a tile pixel covers 8 x 8 source pixels, sampled at offsets 1, 3, 5, 7 along each axis
            source.Add(Frames.Newest, 0, 0, 0, TestPictures.With((1, 1, 26), (3, 1, 26), (0, 0, 26)));

            var tile = await render(service, 0, 0, 0);

            // samples (1,1) and (3,1) hit: 2 of 16; the echo at (0,0) is not sampled
            Png.AssertColor(Png.Pixel(tile, 0, 0), 220, 220, 30, (int)Math.Round(255 * 2 / 16.0));
            Assert.Equal(new[] { (0, 0) }, Png.VisiblePixels(tile));
        }

        [Fact]
        public async Task TheWorldTileIsMadeFromThePictureZeroZero()
        {
            var (service, source, _) = build();
            // the whole world picture at zoom 3 (native) = tiles x 0..7; tile (2, 3) holds picture pixels (512.., 768..)
            source.Add(Frames.Newest, 0, 0, 0, TestPictures.With((512 + 7, 768 + 9, 26)));

            var tile = await render(service, 3, 2, 3);

            Png.AssertColor(Png.Pixel(tile, 7, 9), 220, 220, 30, 255);
            Assert.Equal(new[] { new FakeRadarPictureSource.Call(Frames.Newest, 0, 0, 0) }, source.Calls);
        }

        [Fact]
        public async Task ATileOutsideTheRangeIsRefused()
        {
            var (service, _, _) = build();
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RenderTileAsync(Frames.Newest, 13, 0, 0, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RenderTileAsync(Frames.Newest, 2, 4, 0, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RenderTileAsync(Frames.Newest, 2, 0, -1, CancellationToken.None));
        }

        // ── caches and sharing ───────────────────────────────────────────────────────────────────

        [Fact]
        public async Task ASecondRenderOfTheSameTileMakesNoSourceCall()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With((1034, 532, 26)));

            var first = await service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);
            var calls = source.Calls.Count;
            var second = await service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);

            Assert.Equal(1, calls);
            Assert.Equal(calls, source.Calls.Count);
            Assert.Same(first, second);
        }

        [Fact]
        public async Task TilesOfTheSamePictureShareItsDownload()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With((1034, 532, 26)));

            await service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);
            await service.RenderTileAsync(Frames.Newest, 7, X7 + 1, Y7, CancellationToken.None);   // the next tile east, in the same picture
            await service.RenderTileAsync(Frames.Newest, 7, X7, Y7 + 1, CancellationToken.None);

            Assert.Equal(1, source.CallsTo(Frames.Newest, 2, 8, 5));
        }

        [Fact]
        public async Task AMissingPictureIsNotAskedForAgainForAMinute()
        {
            var (service, source, time) = build();
            await service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);
            var calls = source.Calls.Count;
            Assert.Equal(3, calls);

            await service.RenderTileAsync(Frames.Newest, 7, X7 + 1, Y7, CancellationToken.None);   // another tile, same missing pictures
            Assert.Equal(calls, source.Calls.Count);

            time.Now = time.Now.AddSeconds(61);
            await service.RenderTileAsync(Frames.Newest, 7, X7 + 2, Y7, CancellationToken.None);
            Assert.Equal(calls * 2, source.Calls.Count);
        }

        [Fact]
        public async Task AFailureIsNotCachedSoTheNextRequestAsksAgain()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With((1034, 532, 26)));
            source.Failure = new RadarUpstreamException("HTTP 502");

            await Assert.ThrowsAsync<RadarUpstreamException>(() => service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None));

            source.Failure = null;
            var tile = await render(service, 7, X7, Y7);
            Png.AssertColor(Png.Pixel(tile, 10, 20), 220, 220, 30, 255);
            Assert.Equal(2, source.CallsTo(Frames.Newest, 2, 8, 5));
        }

        [Fact]
        public async Task ConcurrentRequestsForTheSameTileShareOneDownload()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With((1034, 532, 26)));
            var gate = new TaskCompletionSource();
            source.Gate = gate.Task;

            var first = service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);
            var second = service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);
            // a different tile of the same picture shares the picture, not the tile
            var third = service.RenderTileAsync(Frames.Newest, 7, X7 + 1, Y7, CancellationToken.None);
            await waitFor(() => source.Calls.Count >= 1);
            await Task.Delay(100);
            gate.SetResult();
            await Task.WhenAll(first, second, third);

            Assert.Equal(1, source.CallsTo(Frames.Newest, 2, 8, 5));
            Assert.Same(await first, await second);
        }

        [Fact]
        public async Task OneCallersCancellationDoesNotCancelTheSharedWork()
        {
            var (service, source, _) = build();
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With((1034, 532, 26)));
            var gate = new TaskCompletionSource();
            source.Gate = gate.Task;
            using var cancel = new CancellationTokenSource();

            var impatient = service.RenderTileAsync(Frames.Newest, 7, X7, Y7, cancel.Token);
            var patient = service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);
            await waitFor(() => source.Calls.Count >= 1);
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => impatient);
            gate.SetResult();

            Png.AssertColor(Png.Pixel(Png.Decode(await patient), 10, 20), 220, 220, 30, 255);
            Assert.Equal(1, source.CallsTo(Frames.Newest, 2, 8, 5));
        }

        [Fact]
        public async Task OnlyTheConfiguredNumberOfPicturesStayDecoded()
        {
            var (service, source, _) = build(s => s.RadarMaxCachedPictures = 1);
            source.Add(Frames.Newest, 2, 8, 5, TestPictures.With((1034, 532, 26)));
            source.Add(Frames.Newest, 2, 12, 5, TestPictures.With((10, 10, 26)));   // x = 100 at zoom 7 is picture column 12

            await service.RenderTileAsync(Frames.Newest, 7, X7, Y7, CancellationToken.None);       // picture A
            await service.RenderTileAsync(Frames.Newest, 7, 100, Y7, CancellationToken.None);      // picture B pushes A out
            await service.RenderTileAsync(Frames.Newest, 7, X7 + 1, Y7, CancellationToken.None);   // needs A again

            Assert.Equal(2, source.CallsTo(Frames.Newest, 2, 8, 5));
            Assert.Equal(1, source.CallsTo(Frames.Newest, 2, 12, 5));
        }

        [Fact]
        public async Task TheTilesOfDifferentFramesAreSeparate()
        {
            var (service, source, _) = build();
            source.Add(Frames.At(0), 2, 8, 5, TestPictures.With((1034, 532, 26)));
            source.Add(Frames.At(1), 2, 8, 5, TestPictures.With((1034, 532, 24)));

            Png.AssertColor(Png.Pixel(await render(service, 7, X7, Y7, Frames.At(0)), 10, 20), 220, 220, 30, 255);
            Png.AssertColor(Png.Pixel(await render(service, 7, X7, Y7, Frames.At(1)), 10, 20), 117, 208, 89, 255);
        }

        [Fact]
        public async Task OnlyTheConfiguredNumberOfDownloadsRunAtOnce()
        {
            var (service, source, _) = build(s => s.UpstreamConcurrency = 2);
            for (var col = 0; col < 4; col++) source.Add(Frames.Newest, 2, col, 5, TestPictures.With((1, 1, 26)));
            var gate = new TaskCompletionSource();
            source.Gate = gate.Task;

            // four tiles, four different pictures
            var tasks = Enumerable.Range(0, 4).Select(col => service.RenderTileAsync(Frames.Newest, 7, col * 8, Y7, CancellationToken.None)).ToArray();
            await waitFor(() => source.Calls.Count >= 2);
            await Task.Delay(200);
            Assert.Equal(2, source.Calls.Count);   // the other two wait for a free slot

            gate.SetResult();
            await Task.WhenAll(tasks);
            Assert.Equal(4, source.Calls.Count);
        }

        private static async Task waitFor(Func<bool> condition)
        {
            for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
            Assert.True(condition(), "timed out waiting");
        }
    }
}
