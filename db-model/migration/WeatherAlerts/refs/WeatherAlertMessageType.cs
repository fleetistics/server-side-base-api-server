namespace db_model.WeatherAlerts
{
    /// <summary>CAP msgType. The old system's ids; the old system also read the word 'warning' as Alert and so do we.</summary>
    public class WeatherAlertMessageType
    {
        public const short Alert = 1;
        public const short Update = 2;
        public const short Cancel = 3;
        public const short Ack = 4;
        public const short Error = 5;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
