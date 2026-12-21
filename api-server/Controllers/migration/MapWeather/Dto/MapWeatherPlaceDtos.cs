namespace api_server.MapWeather
{
	/// <summary>One saved place of the Weather Pro view. The caller's own; dates are unix seconds on the wire, null properties are left out.</summary>
	public class MapWeatherPlaceDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = "";
		/// <summary>-90 to 90.</summary>
		public double Latitude { get; set; }
		/// <summary>-180 to 180.</summary>
		public double Longitude { get; set; }
		/// <summary>The map zoom to restore, 0 to 22; absent = keep the current zoom.</summary>
		public double? Zoom { get; set; }
		/// <summary>When the place was saved (UTC).</summary>
		public DateTime CreationDate { get; set; }
	}

	/// <summary>Body of POST /api/map-weather/places. Every field but Zoom is required: a missing one is 400 PlaceInvalid, never a silent 0.</summary>
	public class MapWeatherPlaceCreateRequest
	{
		/// <summary>Trimmed by the server; 1 to 60 characters.</summary>
		public string? Name { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		/// <summary>0 to 22, or null to keep the current zoom when the place is opened.</summary>
		public double? Zoom { get; set; }
	}

	/// <summary>Body of PUT /api/map-weather/places/{id}: only the name changes.</summary>
	public class MapWeatherPlaceRenameRequest
	{
		public string? Name { get; set; }
	}
}
