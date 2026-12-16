namespace db_model.WeatherAlerts
{
    /// <summary>How serious the product is, as the providers name it (the later map colours alerts by it): <see cref="WeatherAlert.LevelId"/>. NWS: the VTEC significance letter; ECCC: its alert type; otherwise the last word of the event name.</summary>
    public class WeatherAlertLevel
    {
        public const short Emergency = 1;
        public const short Warning = 2;
        public const short Watch = 3;
        public const short Advisory = 4;
        public const short Statement = 5;
        public const short Other = 6;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
