namespace db_model.WeatherAlerts
{
    /// <summary>How a push body reached the inbox: <see cref="WeatherAlertInbox.SourceId"/>.</summary>
    public class WeatherAlertInboxSource
    {
        public const short Relay = 1;
        public const short Direct = 2;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
