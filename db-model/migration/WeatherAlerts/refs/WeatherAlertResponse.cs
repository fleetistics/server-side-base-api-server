namespace db_model.WeatherAlerts
{
    /// <summary>CAP responseType. The old system's ids.</summary>
    public class WeatherAlertResponse
    {
        public const short Shelter = 1;
        public const short Evacuate = 2;
        public const short Prepare = 3;
        public const short Execute = 4;
        public const short Avoid = 5;
        public const short Monitor = 6;
        public const short Assess = 7;
        public const short AllClear = 8;
        public const short None = 9;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
