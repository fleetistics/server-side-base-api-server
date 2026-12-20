using NetTopologySuite.Geometries;

namespace db_model.WeatherAlerts
{
    /// <summary>
    /// One stay of a vehicle "in reach" of an alert: inside its area, or (only for alerts with a nearby zone) nearby, see <see cref="ProximityId"/>.
    /// Keyed by the alert chain, so an NWS Update does not reset the list. Written by the feeder's matching run (every 60 s): a vehicle that is
    /// now in reach and has no open stay gets one; an open stay whose vehicle is not in reach any more is closed. Inside and nearby are the SAME
    /// row (a vehicle driving in changes the row, it does not start a new stay). A reader that wants "inside" only filters
    /// <c>ProximityId = Inside</c>. Read by the later "alert info" portal page. Kept for <c>WeatherAlerts:Retention:AlertsDays</c> after it ended.
    /// Growth: one row per vehicle and alert it came in reach of, so a big storm is some thousand rows.
    /// </summary>
    public class WeatherAlertDevice
    {
        public long Id { get; set; }
        public int WeatherAlertId { get; set; }
        public int GpsDeviceId { get; set; }
        /// <summary>The device's company when the stay began; the portal filters by it.</summary>
        public int CompanyId { get; set; }
        /// <summary>The time of the position that was first found in reach (inside or nearby).</summary>
        public DateTime EnteredDate { get; set; }
        /// <summary>Null while the vehicle is in reach.</summary>
        public DateTime? LeftDate { get; set; }
        public required Point EnteredLocation { get; set; }
        /// <summary>The time of the newest position found in reach, inside or nearby (moves forward every run). The name is from the time when only "inside" existed.</summary>
        public DateTime LastSeenInsideDate { get; set; }
        /// <summary>The alert's <see cref="WeatherAlert.AreaVersion"/> at the last run that found the vehicle inside; a stay that ends under a newer version ended because the area changed.</summary>
        public int AreaVersion { get; set; }
        /// <summary><see cref="WeatherAlertDeviceLeftReason"/> value; set together with <see cref="LeftDate"/>.</summary>
        public short? LeftReasonId { get; set; }
        /// <summary><see cref="WeatherAlertProximity"/> value at the newest run: Inside, or Nearby (outside the area, inside the nearby zone).</summary>
        public short ProximityId { get; set; } = WeatherAlertProximity.Inside;
        /// <summary>The time of the first position found inside the area; null while the vehicle has only been nearby. Equals <see cref="EnteredDate"/> for a stay that began inside.</summary>
        public DateTime? InsideEnteredDate { get; set; }
        /// <summary>While Nearby: metres from the vehicle to the area at the newest position (about 1 km accurate); null while Inside.</summary>
        public int? DistanceM { get; set; }
        /// <summary>While Nearby: the distance fell by at least <c>Matching:ApproachMinDropM</c> over the last <c>Matching:ApproachWindowMinutes</c> of position time. False while Inside.</summary>
        public bool IsApproaching { get; set; }
        /// <summary>The distance of the trend reference sample (see <see cref="IsApproaching"/>); with <see cref="RefPositionDate"/>.</summary>
        public int? RefDistanceM { get; set; }
        /// <summary>The position time of the trend reference sample; the next sample is compared with it once the window has passed.</summary>
        public DateTime? RefPositionDate { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
