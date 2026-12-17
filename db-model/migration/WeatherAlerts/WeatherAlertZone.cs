using NetTopologySuite.Geometries;

namespace db_model.WeatherAlerts
{
    /// <summary>
    /// Cache of the NWS zone shapes (api.weather.gov/zones/{type}/{code}). Alerts name zones, not shapes. A zone can be 66,000 points, so
    /// code never loads shapes into memory: PostGIS unions them. Refreshed when older than 90 days. A zone the NWS has no shape for is kept with
    /// a null <see cref="Area"/> so it is not asked for again at every poll.
    /// </summary>
    public class WeatherAlertZone
    {
        public int Id { get; set; }
        /// <summary>The UGC code, such as TXC113 (county) or TXZ104 (forecast zone). Unique.</summary>
        public string Code { get; set; } = default!;
        /// <summary><see cref="WeatherAlertZoneKind"/> value.</summary>
        public short KindId { get; set; }
        public string? Name { get; set; }
        public MultiPolygon? Area { get; set; }
        public MultiPolygon? AreaSimplified { get; set; }
        public double? BboxMinLongitude { get; set; }
        public double? BboxMinLatitude { get; set; }
        public double? BboxMaxLongitude { get; set; }
        public double? BboxMaxLatitude { get; set; }
        public DateTime FetchedDate { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
