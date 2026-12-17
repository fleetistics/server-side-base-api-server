namespace db_model.WeatherAlerts
{
    /// <summary>CAP certainty. The old system's ids.</summary>
    public class WeatherAlertCertainty
    {
        public const short Observed = 1;
        public const short Likely = 2;
        public const short Possible = 3;
        public const short Unlikely = 4;
        public const short Unknown = 5;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
