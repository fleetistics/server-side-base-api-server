using db_model.FleetManagement;
using SkiaSharp;

namespace api_server.FleetManagement
{
	public sealed record ProcessedPhoto(byte[] Jpeg, int Width, int Height);

	/// <summary>
	/// Turns an uploaded picture into what is stored: an upright JPEG without metadata, its long side at most <see cref="WorkOrderLimits.PhotoLongSide"/>.
	/// Judged by the decoded content, never by the name or the declared type. Only JPEG, PNG and WebP are accepted.
	/// </summary>
	public interface IWorkOrderPhotoProcessor
	{
		/// <summary>Null when the content is not an accepted picture, or has too many pixels.</summary>
		Task<ProcessedPhoto?> ProcessAsync(byte[] content, CancellationToken cancellationToken);
	}

	public sealed class WorkOrderPhotoProcessor : IWorkOrderPhotoProcessor
	{
		public async Task<ProcessedPhoto?> ProcessAsync(byte[] content, CancellationToken cancellationToken)
		{
			// A decoded picture takes a lot of memory, so only a few are worked on at once.
			await mDecodes.WaitAsync(cancellationToken);
			try
			{
				return await Task.Run(() => Process(content), cancellationToken);
			}
			finally
			{
				mDecodes.Release();
			}
		}

		private static ProcessedPhoto? Process(byte[] content)
		{
			using var data = SKData.CreateCopy(content);
			using var codec = SKCodec.Create(data);
			if (codec == null) return null;
			if (codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)) return null;
			// Known from the header, so a huge picture is refused before any pixel is decoded.
			var full = codec.Info;
			if (full.Width <= 0 || full.Height <= 0 || (long)full.Width * full.Height > WorkOrderLimits.PhotoPixels) return null;

			var longSide = Math.Max(full.Width, full.Height);
			var target = Math.Min(longSide, WorkOrderLimits.PhotoLongSide);
			var scale = (float)target / longSide;

			// Decoded smaller where the format can do it (JPEG, WebP), never smaller than what is kept.
			var decodeSize = new SKSizeI(full.Width, full.Height);
			for (var eighths = 1; eighths < 8; eighths++)
			{
				var size = codec.GetScaledDimensions(eighths / 8f);
				if (Math.Max(size.Width, size.Height) >= target)
				{
					decodeSize = size;
					break;
				}
			}

			// Into sRGB, so the colours stay right after the colour profile is dropped.
			using var srgb = SKColorSpace.CreateSrgb();
			using var decoded = new SKBitmap(new SKImageInfo(decodeSize.Width, decodeSize.Height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb));
			// Anything but Success (also a cut-off file) is refused.
			if (decoded.GetPixels() == IntPtr.Zero || codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success) return null;

			var width = Math.Max(1, (int)Math.Round(full.Width * scale));
			var height = Math.Max(1, (int)Math.Round(full.Height * scale));
			using var resized = width == decodeSize.Width && height == decodeSize.Height ? null
				: decoded.Resize(decoded.Info.WithSize(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
			var picture = resized ?? decoded;

			var origin = codec.EncodedOrigin;
			var turned = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
			var outWidth = turned ? height : width;
			var outHeight = turned ? width : height;
			using var surface = SKSurface.Create(new SKImageInfo(outWidth, outHeight, SKColorType.Rgba8888, SKAlphaType.Premul, srgb));
			if (surface == null) return null;
			var canvas = surface.Canvas;
			// Transparency becomes white: JPEG has none.
			canvas.Clear(SKColors.White);
			canvas.SetMatrix(Upright(origin, width, height));
			using (var image = SKImage.FromBitmap(picture))
			{
				canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
			}
			canvas.Flush();
			using var result = surface.Snapshot();
			using var encoded = result.Encode(SKEncodedImageFormat.Jpeg, 85);
			return encoded == null ? null : new ProcessedPhoto(encoded.ToArray(), outWidth, outHeight);
		}

		/// <summary>The transformation that draws a <paramref name="w"/> x <paramref name="h"/> picture with this EXIF orientation upright.</summary>
		private static SKMatrix Upright(SKEncodedOrigin origin, int w, int h)
		{
			// (scaleX, skewX, transX, skewY, scaleY, transY): x' = scaleX·x + skewX·y + transX, y' = skewY·x + scaleY·y + transY.
			(float, float, float, float, float, float) m = origin switch
			{
				SKEncodedOrigin.TopRight => (-1, 0, w, 0, 1, 0),
				SKEncodedOrigin.BottomRight => (-1, 0, w, 0, -1, h),
				SKEncodedOrigin.BottomLeft => (1, 0, 0, 0, -1, h),
				SKEncodedOrigin.LeftTop => (0, 1, 0, 1, 0, 0),
				SKEncodedOrigin.RightTop => (0, -1, h, 1, 0, 0),
				SKEncodedOrigin.RightBottom => (0, -1, h, -1, 0, w),
				SKEncodedOrigin.LeftBottom => (0, 1, 0, -1, 0, w),
				_ => (1, 0, 0, 0, 1, 0),
			};
			return new SKMatrix(m.Item1, m.Item2, m.Item3, m.Item4, m.Item5, m.Item6, 0, 0, 1);
		}

		private readonly SemaphoreSlim mDecodes = new(2, 2);
	}
}
