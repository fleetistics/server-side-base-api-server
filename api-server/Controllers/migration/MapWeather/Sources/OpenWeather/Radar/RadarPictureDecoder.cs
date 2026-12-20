using SkiaSharp;
using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace api_server.MapWeather
{
	/// <summary>Bytes of an OpenWeather radar WebP -> <see cref="RadarPicture"/>.</summary>
	public static class RadarPictureDecoder
	{
		private static readonly Regex sMin = new(@"data_min=(-?[0-9.]+(?:e-?[0-9]+)?)", RegexOptions.CultureInvariant | RegexOptions.Compiled);
		private static readonly Regex sMax = new(@"data_max=(-?[0-9.]+(?:e-?[0-9]+)?)", RegexOptions.CultureInvariant | RegexOptions.Compiled);

		/// <summary>
		/// The picture, or null (with the reason in <paramref name="problem"/>) when it cannot be decoded, is not 2048 x 2048 or has no value range. The range is in the EXIF text
		/// ("units=dBZ;data_min=1.0;data_max=54.0"), which in a WebP file comes AFTER the pixel data, so the whole file is scanned (as Latin-1), like the web map does.
		/// </summary>
		public static RadarPicture? Decode(byte[] bytes, out string? problem)
		{
			if (!TryReadRange(bytes, out var min, out var max))
			{
				problem = "no data_min/data_max in the picture";
				return null;
			}
			var red = TryDecodeRed(bytes, out var width, out var height, out problem);
			if (red == null) return null;
			if (width != RadarPicture.Side || height != RadarPicture.Side)
			{
				problem = $"the picture is {width} x {height}, not {RadarPicture.Side} x {RadarPicture.Side}";
				return null;
			}
			return new RadarPicture(red, min, max);
		}

		/// <summary>Reads data_min and data_max from anywhere in the bytes.</summary>
		public static bool TryReadRange(byte[] bytes, out double min, out double max)
		{
			var text = Encoding.Latin1.GetString(bytes);
			max = 0;
			return tryReadNumber(sMin, text, out min) && tryReadNumber(sMax, text, out max);
		}

		private static bool tryReadNumber(Regex regex, string text, out double value)
		{
			value = 0;
			var match = regex.Match(text);
			return match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
		}

		/// <summary>
		/// Decodes the picture WITHOUT colour conversion (the pixel values are data, not colours) and keeps the red channel, row by row. Null with a reason when it cannot be decoded.
		/// </summary>
		public static byte[]? TryDecodeRed(byte[] bytes, out int width, out int height, out string? problem)
		{
			width = height = 0;
			problem = null;
			using var data = SKData.CreateCopy(bytes);
			using var codec = SKCodec.Create(data);
			if (codec == null)
			{
				problem = "not an image Skia can decode";
				return null;
			}
			width = codec.Info.Width;
			height = codec.Info.Height;
			if (width <= 0 || height <= 0 || (long)width * height > 64L * 1024 * 1024)
			{
				problem = $"unreasonable picture size {width} x {height}";
				return null;
			}
			// Rgba8888 / unpremultiplied with no colour space: Skia converts nothing, so the red value is what the file holds
			var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
			var rgba = ArrayPool<byte>.Shared.Rent(width * height * 4);
			try
			{
				var handle = GCHandle.Alloc(rgba, GCHandleType.Pinned);
				SKCodecResult result;
				try { result = codec.GetPixels(info, handle.AddrOfPinnedObject()); }
				finally { handle.Free(); }
				if (result != SKCodecResult.Success)
				{
					problem = $"decoding failed: {result}";
					return null;
				}
				var red = new byte[width * height];
				for (var i = 0; i < red.Length; i++) red[i] = rgba[i * 4];
				return red;
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(rgba);
			}
		}
	}
}
