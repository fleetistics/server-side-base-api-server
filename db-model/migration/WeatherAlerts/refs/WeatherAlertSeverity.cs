namespace db_model.WeatherAlerts
{
    /// <summary>CAP severity. The old system's ids.</summary>
    public class WeatherAlertSeverity
    {
        public const short Extreme = 1;
        public const short Severe = 2;
        public const short Moderate = 3;
        public const short Minor = 4;
        public const short Unknown = 5;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        /// <summary>Display colour (hex, like #D50000), for the later map and portal work; null until chosen.</summary>
        public string? Color { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
