namespace db_model.WeatherAlerts
{
    /// <summary>Why a stay of a vehicle inside an alert's area ended: <see cref="WeatherAlertDevice.LeftReasonId"/>.</summary>
    public class WeatherAlertDeviceLeftReason
    {
        public const short DroveOut = 1;
        public const short AlertEnded = 2;
        public const short AreaChanged = 3;
        public const short Hidden = 4;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
