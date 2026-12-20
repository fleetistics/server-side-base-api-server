namespace db_model.WeatherAlerts
{
    /// <summary>How a vehicle relates to an alert's area while a stay is open: <see cref="WeatherAlertDevice.ProximityId"/>.</summary>
    public class WeatherAlertProximity
    {
        /// <summary>The vehicle's position is inside the alert's area.</summary>
        public const short Inside = 1;
        /// <summary>Outside the area, but inside its nearby zone (<see cref="WeatherAlertNearbyPart"/>).</summary>
        public const short Nearby = 2;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
