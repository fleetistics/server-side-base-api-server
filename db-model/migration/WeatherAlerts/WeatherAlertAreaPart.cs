using NetTopologySuite.Geometries;

namespace db_model.WeatherAlerts
{
    /// <summary>
    /// <c>ST_Subdivide(Area, 256)</c> of an alert: small polygons with a GiST index, so "is this vehicle inside the alert" stays cheap
    /// whatever the query plan (a whole 66,000-point area took 10-14 s per run when the planner chose badly, the parts 0.3 s).
    /// Rebuilt by the feeder whenever the alert's area changes. Always reached through the alert, so no company column.
    /// </summary>
    public class WeatherAlertAreaPart
    {
        public long Id { get; set; }
        public int WeatherAlertId { get; set; }
        public required Geometry Part { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
