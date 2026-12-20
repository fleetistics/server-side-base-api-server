namespace api_server.MapWeather
{
	/// <summary>
	/// How the radar pyramid and the XYZ tiles relate. The radar of a frame is level 0 (the world in 1 picture), level 1 (4 x 4 pictures) and level 2 (16 x 16 pictures) of 2048 x 2048 pixels, linear in
	/// Web Mercator, col/row counted from the top-left (west/north), so the world is grid * 2048 pixels wide at a level, and an XYZ tile z/x/y covers u in [x/2^z, (x+1)/2^z] and v in [y/2^z, (y+1)/2^z] of it.
	/// </summary>
	public static class RadarGeometry
	{
		public const string NowcastModel = "nowcast";
		public const string ForecastModel = "forecast";
		public const int TileSize = 256;
		public const int LevelCount = 3;
		public const int MaxZoom = 12;
		public const int FrameStepSeconds = 600;

		private static readonly int[] sGrid = { 1, 4, 16 };
		private static readonly int[] sNativeZoom = { 3, 5, 7 };

		/// <summary>The level of detail to draw at a map zoom: the world in one picture up to zoom 3, 4 x 4 pictures up to zoom 6, then the finest.</summary>
		public static int LevelForZoom(int zoom) => zoom >= 7 ? 2 : zoom >= 4 ? 1 : 0;

		/// <summary>Pictures along one side of the world at a level.</summary>
		public static int Grid(int level) => sGrid[level];

		/// <summary>The zoom at which one pixel of the level's pictures is one pixel of a tile (256 * 2^zoom = grid * 2048): 3, 5 and 7.</summary>
		public static int NativeZoom(int level) => sNativeZoom[level];

		/// <summary>
		/// The pixels of the level's world picture that a tile reads, as inclusive ranges (x may run past the edges, where the world wraps around; y too, where there is nothing).
		/// Coarser than the level's native zoom a tile pixel averages a block of source pixels; finer, it interpolates between the two nearest source pixels (pixel centres), which
		/// reaches one pixel past the tile (only where the interpolation weight is not zero: at the native zoom a tile reads exactly its own 256 pixels).
		/// </summary>
		public static (long XLo, long XHi, long YLo, long YHi) SourceWindow(int level, int z, int x, int y)
		{
			var factor = Math.ScaleB(1.0, NativeZoom(level) - z);   // source pixels per tile pixel
			long x0 = (long)x * TileSize, y0 = (long)y * TileSize;
			if (factor >= 1)
			{
				var step = (long)factor;
				return (x0 * step, (x0 + TileSize) * step - 1, y0 * step, (y0 + TileSize) * step - 1);
			}
			var (xLo, xHi) = interpolationRange(x0, factor);
			var (yLo, yHi) = interpolationRange(y0, factor);
			return (xLo, xHi, yLo, yHi);
		}

		private static (long Lo, long Hi) interpolationRange(long first, double factor)
		{
			var low = (first + 0.5) * factor - 0.5;
			var high = (first + TileSize - 1 + 0.5) * factor - 0.5;
			var highFloor = Math.Floor(high);
			return ((long)Math.Floor(low), (long)highFloor + (high > highFloor ? 1 : 0));
		}

		/// <summary>The pictures of the level (col, row) that cover what a tile reads: columns wrap around the world, rows outside it are left out.</summary>
		public static IReadOnlyList<(int Col, int Row)> PicturesFor(int level, int z, int x, int y)
		{
			var grid = Grid(level);
			var (xLo, xHi, yLo, yHi) = SourceWindow(level, z, x, y);
			var columns = new List<int>();
			for (var c = xLo >> RadarPicture.SideShift; c <= xHi >> RadarPicture.SideShift; c++)
			{
				var wrapped = (int)(((c % grid) + grid) % grid);
				if (!columns.Contains(wrapped)) columns.Add(wrapped);
			}
			var rowLo = Math.Max(0, yLo >> RadarPicture.SideShift);
			var rowHi = Math.Min(grid - 1, yHi >> RadarPicture.SideShift);
			var result = new List<(int, int)>();
			for (var r = rowLo; r <= rowHi; r++)
				foreach (var c in columns) result.Add((c, (int)r));
			return result;
		}
	}
}
