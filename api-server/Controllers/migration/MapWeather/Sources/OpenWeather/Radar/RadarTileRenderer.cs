namespace api_server.MapWeather
{
	/// <summary>The loaded pictures of one frame, by level, column and row (a missing picture is null, so the renderer falls back to a coarser level there).</summary>
	public sealed class RadarPictureSet
	{
		public RadarPictureSet()
		{
			mPictures = new RadarPicture?[RadarGeometry.LevelCount][];
			for (var level = 0; level < mPictures.Length; level++)
			{
				var grid = RadarGeometry.Grid(level);
				mPictures[level] = new RadarPicture?[grid * grid];
			}
		}

		public void Set(int level, int col, int row, RadarPicture? picture) => mPictures[level][row * RadarGeometry.Grid(level) + col] = picture;

		public RadarPicture? Get(int level, int col, int row) => mPictures[level][row * RadarGeometry.Grid(level) + col];

		private readonly RadarPicture?[][] mPictures;
	}

	/// <summary>Cuts a 256 x 256 RGBA tile out of radar pictures. Pure computation, no I/O.</summary>
	public static class RadarTileRenderer
	{
		/// <summary>
		/// The tile z/x/y as unpremultiplied RGBA (256 * 256 * 4 bytes) and whether any pixel is visible. Every source pixel is coloured first (premultiplied, so that a clear neighbour
		/// does not tint the edge of an echo): finer than the level's native zoom the output is interpolated bilinearly between the four nearest source pixels, coarser it is the average of a box
		/// of up to 4 x 4 samples of the footprint. Where the level's picture is missing a pixel is taken from the coarser level's picture, and where there is none it is transparent.
		/// </summary>
		public static byte[] RenderRgba(RadarPictureSet set, int z, int x, int y, out bool anyVisible)
		{
			const int size = RadarGeometry.TileSize;
			var level = RadarGeometry.LevelForZoom(z);
			var factor = Math.ScaleB(1.0, RadarGeometry.NativeZoom(level) - z);   // source pixels per tile pixel
			long x0 = (long)x * size, y0 = (long)y * size;
			var rgba = new byte[size * size * 4];
			anyVisible = false;

			if (factor >= 1)
			{
				var step = (int)factor;
				var n = Math.Min(4, step);
				var offsets = new int[n];
				for (var i = 0; i < n; i++) offsets[i] = (int)((i + 0.5) * step / n);
				var weight = 1f / (n * n);
				for (var oy = 0; oy < size; oy++)
					for (var ox = 0; ox < size; ox++)
					{
						float r = 0, g = 0, b = 0, a = 0;
						for (var j = 0; j < n; j++)
							for (var i = 0; i < n; i++)
								add(set, level, (x0 + ox) * step + offsets[i], (y0 + oy) * step + offsets[j], weight, ref r, ref g, ref b, ref a);
						anyVisible |= store(rgba, (oy * size + ox) * 4, r, g, b, a);
					}
			}
			else
			{
				var columns = new (long First, float Fraction)[size];
				var rows = new (long First, float Fraction)[size];
				for (var o = 0; o < size; o++)
				{
					columns[o] = interpolationPoint(x0 + o, factor);
					rows[o] = interpolationPoint(y0 + o, factor);
				}
				for (var oy = 0; oy < size; oy++)
				{
					var (gy, fy) = rows[oy];
					for (var ox = 0; ox < size; ox++)
					{
						var (gx, fx) = columns[ox];
						float r = 0, g = 0, b = 0, a = 0;
						// taps with weight 0 are skipped, so a tile at the native zoom never reads a neighbouring picture
						if (1 - fx > 0 && 1 - fy > 0) add(set, level, gx, gy, (1 - fx) * (1 - fy), ref r, ref g, ref b, ref a);
						if (fx > 0 && 1 - fy > 0) add(set, level, gx + 1, gy, fx * (1 - fy), ref r, ref g, ref b, ref a);
						if (1 - fx > 0 && fy > 0) add(set, level, gx, gy + 1, (1 - fx) * fy, ref r, ref g, ref b, ref a);
						if (fx > 0 && fy > 0) add(set, level, gx + 1, gy + 1, fx * fy, ref r, ref g, ref b, ref a);
						anyVisible |= store(rgba, (oy * size + ox) * 4, r, g, b, a);
					}
				}
			}
			return rgba;
		}

		/// <summary>The source pixel to the left/above the centre of a tile pixel and how far the centre is from it towards the next one (0..1).</summary>
		private static (long First, float Fraction) interpolationPoint(long tilePixel, double factor)
		{
			var source = (tilePixel + 0.5) * factor - 0.5;
			var first = Math.Floor(source);
			return ((long)first, (float)(source - first));
		}

		/// <summary>Adds the colour of a source pixel of a level (x wraps around the world, y outside it is clear) times a weight; a missing picture falls back to the coarser level.</summary>
		private static void add(RadarPictureSet set, int level, long gx, long gy, float weight, ref float r, ref float g, ref float b, ref float a)
		{
			while (true)
			{
				long size = (long)RadarGeometry.Grid(level) * RadarPicture.Side;
				if (gy < 0 || gy >= size) return;
				gx %= size;
				if (gx < 0) gx += size;
				var picture = set.Get(level, (int)(gx >> RadarPicture.SideShift), (int)(gy >> RadarPicture.SideShift));
				if (picture != null)
				{
					var value = picture.Pixels[(int)(gy & (RadarPicture.Side - 1)) * RadarPicture.Side + (int)(gx & (RadarPicture.Side - 1))];
					if (value == 0) return;
					var colors = picture.PremultipliedColors;
					var at = value * 4;
					r += weight * colors[at];
					g += weight * colors[at + 1];
					b += weight * colors[at + 2];
					a += weight * colors[at + 3];
					return;
				}
				if (level == 0) return;
				// the coarser level has 4 times fewer pixels along a side
				level--;
				gx /= 4;
				gy /= 4;
			}
		}

		/// <summary>Un-premultiplies into the output; true when the pixel is visible.</summary>
		private static bool store(byte[] rgba, int at, float r, float g, float b, float a)
		{
			if (a <= 0.0005f) return false;   // less than a tenth of the smallest alpha step
			rgba[at] = toByte(r / a);
			rgba[at + 1] = toByte(g / a);
			rgba[at + 2] = toByte(b / a);
			rgba[at + 3] = toByte(a * 255);
			return rgba[at + 3] > 0;
		}

		private static byte toByte(float value) => (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
	}
}
