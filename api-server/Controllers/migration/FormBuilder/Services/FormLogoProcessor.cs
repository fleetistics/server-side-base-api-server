using db_model.FleetManagement;
using db_model.FormBuilder;
using SkiaSharp;

namespace api_server.FormBuilder
{
	public enum FormLogoPictureKind
	{
		/// <summary>Not an accepted picture, broken, or too many pixels.</summary>
		Rejected,
		/// <summary>Nothing shines through; the photo processor stores it.</summary>
		Opaque,
		Transparent,
	}

	public sealed record FormLogoPicture(FormLogoPictureKind Kind, byte[]? Png = null, int Width = 0, int Height = 0);

	/// <summary>
	/// Pictures with transparency, which the photo processor would put on white. They become a clean PNG without metadata, upright, the long side at most
	/// <see cref="FormLimits.LogoLongSide"/>. Judged by the decoded content; only JPEG, PNG and WebP are accepted.
	/// </summary>
	public interface IFormLogoProcessor
	{
		Task<FormLogoPicture> ProcessAsync(byte[] content, CancellationToken cancellationToken);
	}

	public sealed class FormLogoProcessor : IFormLogoProcessor
	{
		public async Task<FormLogoPicture> ProcessAsync(byte[] content, CancellationToken cancellationToken)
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

		private static FormLogoPicture Process(byte[] content)
		{
			var rejected = new FormLogoPicture(FormLogoPictureKind.Rejected);
			using var data = SKData.CreateCopy(content);
			using var codec = SKCodec.Create(data);
			if (codec == null) return rejected;
			if (codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)) return rejected;
			// Known from the header, so a huge picture is refused before any pixel is decoded.
			var full = codec.Info;
			if (full.Width <= 0 || full.Height <= 0 || (long)full.Width * full.Height > WorkOrderLimits.PhotoPixels) return rejected;
			if (full.AlphaType == SKAlphaType.Opaque) return new(FormLogoPictureKind.Opaque);

			using var srgb = SKColorSpace.CreateSrgb();
			using var decoded = new SKBitmap(new SKImageInfo(full.Width, full.Height, SKColorType.Rgba8888, SKAlphaType.Premul, srgb));
			// Anything but Success (also a cut-off file) is refused.
			if (decoded.GetPixels() == IntPtr.Zero || codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success) return rejected;
			if (!ShinesThrough(decoded)) return new(FormLogoPictureKind.Opaque);

			var scale = Math.Min(1f, (float)FormLimits.LogoLongSide / Math.Max(full.Width, full.Height));
			var width = Math.Max(1, (int)Math.Round(full.Width * scale));
			var height = Math.Max(1, (int)Math.Round(full.Height * scale));
			using var resized = width == full.Width && height == full.Height ? null
				: decoded.Resize(decoded.Info.WithSize(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
			var picture = resized ?? decoded;

			var origin = codec.EncodedOrigin;
			var turned = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
			var outWidth = turned ? height : width;
			var outHeight = turned ? width : height;
			using var surface = SKSurface.Create(new SKImageInfo(outWidth, outHeight, SKColorType.Rgba8888, SKAlphaType.Premul, srgb));
			if (surface == null) return rejected;
			var canvas = surface.Canvas;
			canvas.Clear(SKColors.Transparent);
			canvas.SetMatrix(Upright(origin, width, height));
			using (var image = SKImage.FromBitmap(picture))
			{
				canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
			}
			canvas.Flush();
			using var result = surface.Snapshot();
			using var encoded = result.Encode(SKEncodedImageFormat.Png, 100);
			return encoded == null ? rejected : new(FormLogoPictureKind.Transparent, encoded.ToArray(), outWidth, outHeight);
		}

		private static bool ShinesThrough(SKBitmap bitmap)
		{
			// Rgba8888: the alpha is every fourth byte, and there is no padding between rows of this width.
			var pixels = bitmap.GetPixelSpan();
			for (var i = 3; i < pixels.Length; i += 4)
			{
				if (pixels[i] != 255) return true;
			}
			return false;
		}

		/// <summary>The transformation that draws a <paramref name="w"/> x <paramref name="h"/> picture with this EXIF orientation upright.</summary>
		private static SKMatrix Upright(SKEncodedOrigin origin, int w, int h)
		{
			// (scaleX, skewX, transX, skewY, scaleY, transY), as in the photo processor.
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
