namespace db_model.WeatherAlerts
{
    /// <summary>CAP category (<c>info.category</c>). The old system's ids; its spelling 'Resque' was a typo, CAP says Rescue.</summary>
    public class WeatherAlertCategory
    {
        public const short Geo = 1;
        public const short Met = 2;
        public const short Safety = 3;
        public const short Security = 4;
        public const short Rescue = 5;
        public const short Fire = 6;
        public const short Health = 7;
        public const short Env = 8;
        public const short Transport = 9;
        public const short Infra = 10;
        public const short Cbrne = 11;
        public const short Other = 12;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
