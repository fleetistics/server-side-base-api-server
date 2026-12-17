using NetTopologySuite.Geometries;

namespace db_model.WeatherAlerts
{
    /// <summary>
    /// One stay of a vehicle inside an alert's area. Keyed by the alert chain, so an NWS Update does not reset the list. Written by the
    /// feeder's matching run (every 60 s): a vehicle that is now inside and has no open stay gets one; an open stay whose vehicle is not
    /// inside any more is closed. Read by the later "alert info" portal page. Kept for <c>WeatherAlerts:Retention:AlertsDays</c> after it ended.
    /// Growth: one row per vehicle and alert it entered, so a big storm is some thousand rows.
    /// </summary>
    public class WeatherAlertDevice
    {
        public long Id { get; set; }
        public int WeatherAlertId { get; set; }
        public int GpsDeviceId { get; set; }
        /// <summary>The device's company when the stay began; the portal filters by it.</summary>
        public int CompanyId { get; set; }
        /// <summary>The time of the position that was first found inside the area.</summary>
        public DateTime EnteredDate { get; set; }
        /// <summary>Null while the vehicle is inside.</summary>
        public DateTime? LeftDate { get; set; }
        public required Point EnteredLocation { get; set; }
        /// <summary>The time of the newest position found inside (moves forward every run).</summary>
        public DateTime LastSeenInsideDate { get; set; }
        /// <summary>The alert's <see cref="WeatherAlert.AreaVersion"/> at the last run that found the vehicle inside; a stay that ends under a newer version ended because the area changed.</summary>
        public int AreaVersion { get; set; }
        /// <summary><see cref="WeatherAlertDeviceLeftReason"/> value; set together with <see cref="LeftDate"/>.</summary>
        public short? LeftReasonId { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
