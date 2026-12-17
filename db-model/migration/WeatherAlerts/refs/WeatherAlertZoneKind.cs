namespace db_model.WeatherAlerts
{
    /// <summary>Which NWS zone list a zone code comes from (the URL segment of api.weather.gov/zones/{type}/{code}): <see cref="WeatherAlertZone.KindId"/>.</summary>
    public class WeatherAlertZoneKind
    {
        public const short County = 1;
        public const short Forecast = 2;
        public const short Fire = 3;
        public const short Marine = 4;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
