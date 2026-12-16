namespace db_model.WeatherAlerts
{
    /// <summary>Who published an alert: <see cref="WeatherAlert.ProviderId"/>. Ids 1-3 are the old system's (MF5), Eccc is new.</summary>
    public class WeatherAlertProvider
    {
        public const short Nws = 1;
        public const short Fema = 2;
        public const short OpenWeather = 3;
        public const short Eccc = 4;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
