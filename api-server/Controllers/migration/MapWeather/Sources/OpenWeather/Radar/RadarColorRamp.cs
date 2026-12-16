namespace api_server.MapWeather
{
	/// <summary>A colour with its opacity: red, green and blue 0..255, alpha 0..1 (not premultiplied).</summary>
	public readonly record struct RadarColor(double R, double G, double B, double A);

	/// <summary>The colour of a reflectivity (dBZ), the same ramp as the web map: linear between the stops in all four channels.</summary>
	public static class RadarColorRamp
	{
		public static readonly IReadOnlyList<(double Dbz, RadarColor Color)> Stops = new (double, RadarColor)[]
		{
			(0, new RadarColor(40, 16, 158, 0)),
			(2, new RadarColor(40, 16, 158, 0.078)),
			(6, new RadarColor(40, 16, 158, 0.392)),
			(10, new RadarColor(0, 101, 154, 0.706)),
			(15, new RadarColor(0, 144, 147, 0.863)),
			(19, new RadarColor(0, 179, 125, 0.941)),
			(24, new RadarColor(117, 208, 89, 1)),
			(26, new RadarColor(220, 220, 30, 1)),
			(29, new RadarColor(244, 202, 8, 1)),
			(32, new RadarColor(245, 168, 24, 1)),
			(35, new RadarColor(236, 130, 63, 1)),
			(38, new RadarColor(205, 75, 75, 1)),
			(41, new RadarColor(182, 45, 100, 1)),
			(44, new RadarColor(156, 16, 109, 1)),
			(47, new RadarColor(125, 0, 108, 1)),
			(50, new RadarColor(92, 0, 100, 1)),
			(100, new RadarColor(0, 0, 0, 1)),
		};

		/// <summary>Below the first stop (and for NaN) transparent, above the last stop the last colour.</summary>
		public static RadarColor Evaluate(double dbz)
		{
			if (double.IsNaN(dbz) || dbz < Stops[0].Dbz) return default;
			var last = Stops[^1];
			if (dbz >= last.Dbz) return last.Color;
			for (var i = 1; i < Stops.Count; i++)
			{
				var (hiDbz, hi) = Stops[i];
				if (dbz > hiDbz) continue;
				var (loDbz, lo) = Stops[i - 1];
				var t = (dbz - loDbz) / (hiDbz - loDbz);
				return new RadarColor(lo.R + (hi.R - lo.R) * t, lo.G + (hi.G - lo.G) * t, lo.B + (hi.B - lo.B) * t, lo.A + (hi.A - lo.A) * t);
			}
			return last.Color;
		}
	}
}
