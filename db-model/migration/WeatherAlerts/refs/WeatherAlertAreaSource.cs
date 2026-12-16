namespace db_model.WeatherAlerts
{
    /// <summary>Where an alert's area came from: <see cref="WeatherAlert.AreaSourceId"/>. Null on the alert means it has no area.</summary>
    public class WeatherAlertAreaSource
    {
        /// <summary>The message carried its own polygons (NWS storm polygons, ECCC areas, IPAWS, OpenWeather). They win over zones.</summary>
        public const short Polygons = 1;
        /// <summary>Union of the cached NWS zone shapes named by the message's zone codes.</summary>
        public const short Zones = 2;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
