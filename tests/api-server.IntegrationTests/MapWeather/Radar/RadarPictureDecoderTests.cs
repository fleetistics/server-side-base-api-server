using api_server.MapWeather;
using SkiaSharp;
using System.Text;

namespace api_server.IntegrationTests.MapWeather
{
    public class RadarPictureDecoderTests
    {
        private const string Exif = "units=dBZ;data_min=1.0;data_max=54.0";

        private static byte[] append(byte[] bytes, string text) => bytes.Concat(Encoding.ASCII.GetBytes(text)).ToArray();

        /// <summary>A lossless WebP of a grey picture: red = green = blue = value(x, y), opaque.</summary>
        private static byte[] webp(int width, int height, Func<int, int, byte> value)
        {
            using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var v = value(x, y);
                    var at = (y * width + x) * 4;
                    pixels[at] = pixels[at + 1] = pixels[at + 2] = v;
                    pixels[at + 3] = 255;
                }
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
            using var pixmap = bitmap.PeekPixels();
            using var data = pixmap.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 100));
            Assert.NotNull(data);
            return data.ToArray();
        }

        // ── the value range in the EXIF text ─────────────────────────────────────────────────────

        [Theory]
        [InlineData("units=dBZ;data_min=1.0;data_max=54.0", 1.0, 54.0)]
        [InlineData("data_min=-32.5;data_max=95", -32.5, 95)]
        [InlineData("data_min=1e-3;data_max=5.4e1", 0.001, 54)]          // exponent form, with and without a sign
        [InlineData("data_min=2.5e-1;data_max=1e2", 0.25, 100)]
        [InlineData("x;data_max=7.5;data_min=0.5;y", 0.5, 7.5)]          // either order
        public void TheRangeIsReadFromTheText(string text, double min, double max)
        {
            Assert.True(RadarPictureDecoder.TryReadRange(Encoding.Latin1.GetBytes(text), out var gotMin, out var gotMax));
            Assert.Equal(min, gotMin, 9);
            Assert.Equal(max, gotMax, 9);
        }

        [Fact]
        public void TheRangeIsFoundBetweenBinaryBytes()
        {
            // like the web map: the whole file is read as Latin-1, the text can be anywhere (in WebP it follows the pixel data)
            var bytes = new byte[] { 0xFF, 0xD8, 0x00, 0x80, 0xFE }.Concat(Encoding.ASCII.GetBytes(Exif)).Concat(new byte[] { 0x00, 0xFF, 0x7F }).ToArray();
            Assert.True(RadarPictureDecoder.TryReadRange(bytes, out var min, out var max));
            Assert.Equal((1.0, 54.0), (min, max));
        }

        [Theory]
        [InlineData("units=dBZ")]
        [InlineData("data_min=1.0")]
        [InlineData("data_max=54.0")]
        [InlineData("data_min=;data_max=54.0")]
        [InlineData("data_min=.;data_max=54.0")]
        public void WithoutBothNumbersThereIsNoRange(string text)
        {
            Assert.False(RadarPictureDecoder.TryReadRange(Encoding.ASCII.GetBytes(text), out _, out _));
        }

        // ── decoding ─────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void AWebpIsDecodedToItsRedChannelWithoutColourChanges()
        {
            // all 256 values appear, so any conversion (gamma, premultiplication, a colour profile) would show
            var bytes = webp(16, 16, (x, y) => (byte)(y * 16 + x));
            var red = RadarPictureDecoder.TryDecodeRed(bytes, out var width, out var height, out var problem);
            Assert.Null(problem);
            Assert.Equal((16, 16), (width, height));
            Assert.NotNull(red);
            Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)i), red);
        }

        [Fact]
        public void BytesAfterThePictureDoNotStopTheDecoder()
        {
            // Skia reads a WebP that has the text appended after it (the real pictures carry it in an EXIF chunk behind the pixel data)
            var pure = webp(16, 16, (x, y) => (byte)(y * 16 + x));
            var withText = append(pure, Exif);

            var red = RadarPictureDecoder.TryDecodeRed(withText, out _, out _, out var problem);

            Assert.Null(problem);
            Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)i), red);
            Assert.True(RadarPictureDecoder.TryReadRange(withText, out var min, out var max));
            Assert.Equal((1.0, 54.0), (min, max));
        }

        [Fact]
        public void AFullSizePictureBecomesARadarPictureWithItsRange()
        {
            // a diagonal gradient 0..250 and a marked pixel
            var bytes = append(webp(RadarPicture.Side, RadarPicture.Side, (x, y) => x == 1500 && y == 700 ? (byte)255 : (byte)((x + y) % 251)), Exif);

            var picture = RadarPictureDecoder.Decode(bytes, out var problem);

            Assert.Null(problem);
            Assert.NotNull(picture);
            Assert.Equal((1.0, 54.0), (picture.Min, picture.Max));
            Assert.Equal(RadarPicture.Side * RadarPicture.Side, picture.Pixels.Length);
            Assert.Equal(255, picture.Pixels[700 * RadarPicture.Side + 1500]);
            Assert.Equal((byte)((3 + 5) % 251), picture.Pixels[5 * RadarPicture.Side + 3]);
            Assert.Equal(54.0, picture.DbzAt(1500, 700), 9);
        }

        [Fact]
        public void AnUnusablePictureIsNullWithAReason()
        {
            var full = webp(RadarPicture.Side, RadarPicture.Side, (x, y) => 7);

            Assert.Null(RadarPictureDecoder.Decode(full, out var noRange));            // no data_min/data_max
            Assert.Contains("data_min", noRange);

            Assert.Null(RadarPictureDecoder.Decode(append(webp(16, 16, (x, y) => 7), Exif), out var wrongSize));   // not 2048 x 2048
            Assert.Contains("16 x 16", wrongSize);

            Assert.Null(RadarPictureDecoder.Decode(Encoding.ASCII.GetBytes("<html>" + Exif + "</html>"), out var notAnImage));
            Assert.NotNull(notAnImage);
        }

        [Fact]
        public void APictureWithTheWrongNumberOfPixelsIsRefused()
        {
            Assert.Throws<ArgumentException>(() => new RadarPicture(new byte[10], 0, 1));
        }
    }
}
