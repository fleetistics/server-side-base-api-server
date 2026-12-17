namespace db_model.WeatherAlerts
{
    /// <summary>Why an alert chain ended: <see cref="WeatherAlert.EndReasonId"/>.</summary>
    public class WeatherAlertEndReason
    {
        public const short Expired = 1;
        public const short Cancelled = 2;
        public const short Vanished = 3;
        public const short Ended = 4;
        public const short Replaced = 5;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
