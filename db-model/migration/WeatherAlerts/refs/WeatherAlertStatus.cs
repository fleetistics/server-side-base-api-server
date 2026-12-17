namespace db_model.WeatherAlerts
{
    /// <summary>CAP status. Only <see cref="Actual"/> messages create or change an alert; the others are stored for audit. The old system's ids.</summary>
    public class WeatherAlertStatus
    {
        public const short Actual = 1;
        public const short Exercise = 2;
        public const short System = 3;
        public const short Test = 4;
        public const short Draft = 5;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
