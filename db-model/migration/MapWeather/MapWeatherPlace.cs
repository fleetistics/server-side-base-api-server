namespace db_model.MapWeather
{
    /// <summary>
    /// A place a Weather Pro user saved on the company map: the user's own name and a point. It belongs to one user in one company
    /// (companyMapWeatherPlaces_plan.md). No geocoder text is stored: the name is what the user typed or confirmed, and the point is the
    /// coordinates sent with it, so nothing here depends on the terms of a geocoding provider. Personal data: the name and the point are
    /// the user's own, so a place is only ever shown to its owner and never logged.
    /// </summary>
    public class MapWeatherPlace
    {
        public int Id { get; set; }

        /// <summary>The owner. Cascade: a deleted user leaves no places behind.</summary>
        public int UserId { get; set; }
        /// <summary>The company of the owner's token when the place was saved. Never taken from a request body. Cascade, as <see cref="UserId"/>.</summary>
        public int CompanyId { get; set; }

        /// <summary>Trimmed, 1 to <see cref="MapWeatherPlaceLimits.MaxNameLength"/> characters. Unique per (user, company) ignoring case (a case-insensitive column).</summary>
        public string Name { get; set; } = "";
        /// <summary>WGS84 degrees, -90 to 90.</summary>
        public double Latitude { get; set; }
        /// <summary>WGS84 degrees, -180 to 180.</summary>
        public double Longitude { get; set; }
        /// <summary>The map zoom to restore, 0 to 22. Null = keep the current zoom.</summary>
        public double? Zoom { get; set; }

        /// <summary>UTC. Set once on insert.</summary>
        public DateTime CreationDate { get; set; }
        public DateTime LatestUpdate { get; set; }
    }

    /// <summary>The limits of the saved places, in one place for the table, the service and the tests.</summary>
    public static class MapWeatherPlaceLimits
    {
        /// <summary>Places one user may keep in one company.</summary>
        public const int MaxPlacesPerUser = 20;
        public const int MaxNameLength = 60;
        public const double MaxZoom = 22;
    }
}
