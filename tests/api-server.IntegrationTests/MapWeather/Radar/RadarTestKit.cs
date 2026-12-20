using api_server.MapWeather;
using SkiaSharp;
using System.Collections.Concurrent;

namespace api_server.IntegrationTests.MapWeather
{
    /// <summary>Radar pictures made in memory. The default range is 0..255 so that a pixel value IS its dBZ (26 is exactly the 26 dBZ stop of the ramp).</summary>
    internal static class TestPictures
    {
        public static RadarPicture With(params (int X, int Y, byte Value)[] pixels) => With(0, 255, pixels);

        public static RadarPicture With(double min, double max, params (int X, int Y, byte Value)[] pixels)
        {
            var data = new byte[RadarPicture.Side * RadarPicture.Side];
            foreach (var (x, y, value) in pixels) data[y * RadarPicture.Side + x] = value;
            return new RadarPicture(data, min, max);
        }

        /// <summary>A lossless WebP of a 2048 x 2048 grey picture (red = green = blue = value, opaque), with the EXIF-like text appended behind it as the real files carry it.</summary>
        public static byte[] Webp(string trailingText, params (int X, int Y, byte Value)[] pixels)
        {
            var side = RadarPicture.Side;
            var rgba = new byte[side * side * 4];
            for (var i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
            foreach (var (x, y, value) in pixels)
            {
                var at = (y * side + x) * 4;
                rgba[at] = rgba[at + 1] = rgba[at + 2] = value;
            }
            using var bitmap = new SKBitmap(new SKImageInfo(side, side, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            System.Runtime.InteropServices.Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
            using var pixmap = bitmap.PeekPixels();
            using var data = pixmap.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 100));
            Assert.NotNull(data);
            return data.ToArray().Concat(System.Text.Encoding.ASCII.GetBytes(trailingText)).ToArray();
        }

        public static RadarPicture Filled(byte value) => new(Enumerable.Repeat(value, RadarPicture.Side * RadarPicture.Side).ToArray(), 0, 255);
    }

    /// <summary>A radar upstream that serves what the test put in it, counts every call, and can be made to fail or to wait.</summary>
    internal sealed class FakeRadarPictureSource : IRadarPictureSource
    {
        public readonly record struct Call(long Frame, int Level, int Col, int Row, string Model = "nowcast");

        private readonly Dictionary<Call, RadarPicture> mPictures = new();
        private readonly ConcurrentQueue<Call> mCalls = new();

        public void Add(long frame, int level, int col, int row, RadarPicture picture, string model = "nowcast") => mPictures[new Call(frame, level, col, row, model)] = picture;

        /// <summary>A level-0 picture of the forecast model for each frame from <paramref name="fromFrame"/> up to and including <paramref name="untilFrame"/> (every 600 s).</summary>
        public void AddForecastRange(long fromFrame, long untilFrame)
        {
            for (var f = fromFrame; f <= untilFrame; f += 600) Add(f, 0, 0, 0, TestPictures.With(), "forecast");
        }

        public IReadOnlyList<Call> Calls => mCalls.ToArray();
        public int CallsTo(long frame, int level, int col, int row) => mCalls.Count(c => c == new Call(frame, level, col, row));
        public int CallsToModel(string model) => mCalls.Count(c => c.Model == model);

        /// <summary>When set, every call fails with it.</summary>
        public Exception? Failure { get; set; }
        /// <summary>When set, every call waits for it before it answers.</summary>
        public Task? Gate { get; set; }

        public async Task<RadarPicture?> GetPictureAsync(string model, long frameTime, int level, int col, int row, CancellationToken cancellationToken)
        {
            var call = new Call(frameTime, level, col, row, model);
            mCalls.Enqueue(call);
            if (Gate != null) await Gate;
            if (Failure != null) throw Failure;
            return mPictures.TryGetValue(call, out var picture) ? picture : null;
        }
    }

    internal static class Png
    {
        /// <summary>A PNG as unpremultiplied RGBA, row by row, decoded without colour conversion.</summary>
        public static (int Width, int Height, byte[] Rgba) Decode(byte[] png)
        {
            using var data = SKData.CreateCopy(png);
            using var codec = SKCodec.Create(data);
            Assert.NotNull(codec);
            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            var rgba = new byte[info.Width * info.Height * 4];
            var handle = System.Runtime.InteropServices.GCHandle.Alloc(rgba, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { Assert.Equal(SKCodecResult.Success, codec.GetPixels(info, handle.AddrOfPinnedObject())); }
            finally { handle.Free(); }
            return (info.Width, info.Height, rgba);
        }

        public static (byte R, byte G, byte B, byte A) Pixel((int Width, int Height, byte[] Rgba) image, int x, int y)
        {
            var at = (y * image.Width + x) * 4;
            return (image.Rgba[at], image.Rgba[at + 1], image.Rgba[at + 2], image.Rgba[at + 3]);
        }

        public static List<(int X, int Y)> VisiblePixels((int Width, int Height, byte[] Rgba) image)
        {
            var result = new List<(int, int)>();
            for (var y = 0; y < image.Height; y++)
                for (var x = 0; x < image.Width; x++)
                    if (image.Rgba[(y * image.Width + x) * 4 + 3] > 0) result.Add((x, y));
            return result;
        }

        public static void AssertColor((byte R, byte G, byte B, byte A) actual, int r, int g, int b, int a, int tolerance = 1)
        {
            Assert.InRange(actual.R, r - tolerance, r + tolerance);
            Assert.InRange(actual.G, g - tolerance, g + tolerance);
            Assert.InRange(actual.B, b - tolerance, b + tolerance);
            Assert.InRange(actual.A, a - tolerance, a + tolerance);
        }
    }

    internal static class Frames
    {
        /// <summary>Wednesday 2026-10-21 12:07:30 UTC, in the middle of the 12:00 frame.</summary>
        public static readonly DateTime Now = new(2026, 10, 21, 12, 7, 30, DateTimeKind.Utc);
        public static long Newest => At(0);
        /// <summary>The frame this many 10-minute steps before the newest one.</summary>
        public static long At(int stepsBack) => new DateTimeOffset(new DateTime(2026, 10, 21, 12, 0, 0, DateTimeKind.Utc)).ToUnixTimeSeconds() - stepsBack * 600L;
    }

    /// <summary>A clock the test sets.</summary>
    internal sealed class FixedTime : TimeProvider
    {
        public FixedTime(DateTime utc) { Now = utc; }
        public DateTime Now { get; set; }
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Now, DateTimeKind.Utc));
    }
}
