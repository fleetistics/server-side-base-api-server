namespace api_server.MapWeather
{
	/// <summary>
	/// One decoded radar picture: the red channel of the 2048 x 2048 grey picture (0 = no echo) and the range it stands for (dBZ = min + pixel / 255 * (max - min)).
	/// The range differs from picture to picture. The colour of each of the 255 possible pixel values is worked out once, premultiplied, for the tile renderer.
	/// </summary>
	public sealed class RadarPicture
	{
		public const int Side = 2048;
		public const int SideShift = 11;   // 2048 = 1 << 11

		public RadarPicture(byte[] pixels, double min, double max)
		{
			if (pixels.Length != Side * Side) throw new ArgumentException($"A radar picture has {Side * Side} pixels, not {pixels.Length}.", nameof(pixels));
			Pixels = pixels;
			Min = min;
			Max = max;
			var colors = new float[256 * 4];   // r*a, g*a, b*a (0..255) and a (0..1) per pixel value; value 0 stays transparent
			for (var p = 1; p < 256; p++)
			{
				var color = RadarColorRamp.Evaluate(min + p / 255.0 * (max - min));
				colors[p * 4] = (float)(color.R * color.A);
				colors[p * 4 + 1] = (float)(color.G * color.A);
				colors[p * 4 + 2] = (float)(color.B * color.A);
				colors[p * 4 + 3] = (float)color.A;
			}
			PremultipliedColors = colors;
		}

		/// <summary>The red channel, row by row.</summary>
		public byte[] Pixels { get; }
		public double Min { get; }
		public double Max { get; }
		/// <summary>For every pixel value 0..255 four floats: premultiplied red, green, blue (0..255) and alpha (0..1).</summary>
		public float[] PremultipliedColors { get; }

		/// <summary>The reflectivity at a pixel, or NaN for no echo.</summary>
		public double DbzAt(int x, int y)
		{
			var p = Pixels[y * Side + x];
			return p == 0 ? double.NaN : Min + p / 255.0 * (Max - Min);
		}
	}
}
