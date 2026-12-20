using NetTopologySuite.Geometries;

namespace db_model.WeatherAlerts
{
    /// <summary>
    /// <c>ST_Subdivide(ST_Buffer(AreaSimplified, NearbyDistanceM), 256)</c> of an alert: the "nearby zone" (the area plus a band around it), in small
    /// pieces with a GiST index like <see cref="WeatherAlertAreaPart"/>, so the matching stays a point-in-piece test. A separate table on purpose:
    /// <see cref="WeatherAlertAreaPart"/> keeps meaning "the area itself" for every existing reader. Only alerts with a nearby rule have parts.
    /// Rebuilt by the feeder whenever the area, the kind, the level or the rule's distance changes. Always reached through the alert.
    /// </summary>
    public class WeatherAlertNearbyPart
    {
        public long Id { get; set; }
        public int WeatherAlertId { get; set; }
        public required Geometry Part { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
