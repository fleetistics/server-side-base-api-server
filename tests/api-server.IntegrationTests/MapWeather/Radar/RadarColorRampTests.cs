using api_server.MapWeather;

namespace api_server.IntegrationTests.MapWeather
{
    public class RadarColorRampTests
    {
        private static void assertColor(RadarColor c, double r, double g, double b, double a)
        {
            Assert.Equal(r, c.R, 6);
            Assert.Equal(g, c.G, 6);
            Assert.Equal(b, c.B, 6);
            Assert.Equal(a, c.A, 6);
        }

        [Theory]
        [InlineData(0, 40, 16, 158, 0)]
        [InlineData(2, 40, 16, 158, 0.078)]
        [InlineData(10, 0, 101, 154, 0.706)]
        [InlineData(24, 117, 208, 89, 1)]
        [InlineData(26, 220, 220, 30, 1)]
        [InlineData(50, 92, 0, 100, 1)]
        [InlineData(100, 0, 0, 0, 1)]
        public void EveryStopIsItsOwnColour(double dbz, double r, double g, double b, double a)
        {
            assertColor(RadarColorRamp.Evaluate(dbz), r, g, b, a);
        }

        [Fact]
        public void BetweenTwoStopsAllFourChannelsAreInterpolatedLinearly()
        {
            // 4 dBZ is half way from the 2 stop (40,16,158, 0.078) to the 6 stop (40,16,158, 0.392): only the alpha changes
            assertColor(RadarColorRamp.Evaluate(4), 40, 16, 158, 0.235);
            // 12.5 is half way from 10 (0,101,154, 0.706) to 15 (0,144,147, 0.863)
            assertColor(RadarColorRamp.Evaluate(12.5), 0, 122.5, 150.5, 0.7845);
            // a quarter of the way from 50 (92,0,100,1) to 100 (0,0,0,1)
            assertColor(RadarColorRamp.Evaluate(62.5), 69, 0, 75, 1);
        }

        [Theory]
        [InlineData(-0.001)]
        [InlineData(-20)]
        [InlineData(double.NaN)]
        public void BelowTheFirstStopItIsTransparent(double dbz)
        {
            Assert.Equal(default, RadarColorRamp.Evaluate(dbz));
        }

        [Theory]
        [InlineData(100.5)]
        [InlineData(250)]
        [InlineData(double.PositiveInfinity)]
        public void AboveTheLastStopItIsTheLastColour(double dbz)
        {
            assertColor(RadarColorRamp.Evaluate(dbz), 0, 0, 0, 1);
        }

        [Fact]
        public void PixelZeroIsNoEchoAndStaysTransparentWhateverTheRange()
        {
            // even a range whose minimum would be a strong echo: pixel 0 is "no echo" and never coloured
            var picture = TestPictures.With(40, 60);
            Assert.Equal(new float[] { 0, 0, 0, 0 }, picture.PremultipliedColors.Take(4).ToArray());
            Assert.True(double.IsNaN(picture.DbzAt(0, 0)));
        }

        [Fact]
        public void PixelValuesMapToDbzByTheRangeOfThePictureAndAreColouredPremultiplied()
        {
            // range 1..54: value 255 is 54 dBZ, value 1 is 1 + 53/255
            var picture = TestPictures.With(1.0, 54.0, (5, 6, 255), (7, 8, 1));
            Assert.Equal(54.0, picture.DbzAt(5, 6), 9);
            Assert.Equal(1 + 53.0 / 255, picture.DbzAt(7, 8), 9);

            var expected = RadarColorRamp.Evaluate(54.0);   // between 50 (92,0,100) and 100 (0,0,0), 8 % of the way
            var lut = picture.PremultipliedColors;
            Assert.Equal(expected.A, lut[255 * 4 + 3], 5);
            Assert.Equal(expected.R * expected.A, lut[255 * 4], 3);
            Assert.Equal(expected.B * expected.A, lut[255 * 4 + 2], 3);
            // a weak echo has a low alpha, and its colour channels are scaled by it (premultiplied)
            Assert.InRange(lut[1 * 4 + 3], 0.0, 0.09);
            Assert.Equal(40 * lut[1 * 4 + 3], lut[1 * 4], 3);
        }
    }
}
