namespace db_model.WeatherAlerts
{
    /// <summary>
    /// The hazard an alert is about (Tornado, Frost, ...): our own short list. Providers' event types are mapped into it
    /// (<see cref="WeatherAlertEventType.EventKindId"/>); the later map work picks the icon from the kind and the colour from the
    /// level. The constants are the seeded rows; an administrator may add kinds, so an Id is not always a constant.
    /// </summary>
    public class WeatherAlertEventKind
    {
        public const short Tornado = 1;
        public const short SevereThunderstorm = 2;
        public const short Lightning = 3;
        public const short Rain = 4;
        public const short Flood = 5;
        public const short WinterStorm = 6;
        public const short Freeze = 7;
        public const short Cold = 8;
        public const short Heat = 9;
        public const short Wind = 10;
        public const short Fog = 11;
        public const short Dust = 12;
        public const short Smoke = 13;
        public const short Fire = 14;
        public const short Hurricane = 15;
        public const short StormSurge = 16;
        public const short Tsunami = 17;
        public const short HighSurf = 18;
        public const short Marine = 19;
        public const short Avalanche = 20;
        public const short CivilEmergency = 21;
        public const short Test = 22;
        /// <summary>The fallback: every event type starts here until somebody maps it.</summary>
        public const short General = 23;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public string? ToolTip { get; set; }
        /// <summary><see cref="WeatherAlertEventKindStatus"/> value.</summary>
        public short StatusId { get; set; } = WeatherAlertEventKindStatus.Active;
        /// <summary>
        /// The map icon kind of this hazard: <c>200 + Id</c> for the seeded kinds (<see cref="db_model.MapIcons.MapIconWeatherCatalog"/>); null for a kind added
        /// later until its map icon kind is added. Deliberately a plain column without a foreign key (the map icon tables are not touched by the weather feed).
        /// </summary>
        public short? MapIconKindId { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
