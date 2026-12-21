using db_model.WeatherAlerts;

namespace db_model.MapIcons
{
    /// <summary>
    /// The weather category's kinds and states (companyMapWeatherIcons_plan.md section 2). Every weather alert kind has a map icon kind and every alert level a map icon
    /// state, and the ids are tied by arithmetic so the two tables need no join: <c>200 + the alert kind id</c> and <c>200 + the level id</c>.
    /// The keys are what the client names them by (<c>tornado</c>, <c>warning</c>). A kind an administrator adds to the alert kinds later needs its map icon kind added
    /// in the same script (<c>200 + its id</c>); until then its <c>MapIconKindId</c> is null and the alert resolves through its level row.
    /// </summary>
    public static class MapIconWeatherCatalog
    {
        /// <summary>Added to a weather alert kind id or level id to get its map icon kind id or state id.</summary>
        public const short IdOffset = 200;

        public static short KindId(short alertKindId) => (short)(IdOffset + alertKindId);
        public static short StateId(short alertLevelId) => (short)(IdOffset + alertLevelId);

        /// <summary>The 23 alert kinds: the alert kind id, the map icon kind key and the name (the alert kind's own name).</summary>
        public static readonly IReadOnlyList<(short AlertKindId, string Key, string Name)> Kinds =
        [
            (WeatherAlertEventKind.Tornado, "tornado", "Tornado"),
            (WeatherAlertEventKind.SevereThunderstorm, "severe_thunderstorm", "Severe Thunderstorm"),
            (WeatherAlertEventKind.Lightning, "lightning", "Lightning"),
            (WeatherAlertEventKind.Rain, "rain", "Rain"),
            (WeatherAlertEventKind.Flood, "flood", "Flood"),
            (WeatherAlertEventKind.WinterStorm, "winter_storm", "Winter Storm / Snow & Ice"),
            (WeatherAlertEventKind.Freeze, "freeze", "Freeze / Frost"),
            (WeatherAlertEventKind.Cold, "cold", "Cold"),
            (WeatherAlertEventKind.Heat, "heat", "Heat"),
            (WeatherAlertEventKind.Wind, "wind", "Wind"),
            (WeatherAlertEventKind.Fog, "fog", "Fog"),
            (WeatherAlertEventKind.Dust, "dust", "Dust"),
            (WeatherAlertEventKind.Smoke, "smoke", "Smoke / Air Quality"),
            (WeatherAlertEventKind.Fire, "fire", "Fire"),
            (WeatherAlertEventKind.Hurricane, "hurricane", "Hurricane / Tropical"),
            (WeatherAlertEventKind.StormSurge, "storm_surge", "Storm Surge"),
            (WeatherAlertEventKind.Tsunami, "tsunami", "Tsunami"),
            (WeatherAlertEventKind.HighSurf, "high_surf", "High Surf / Rip Current"),
            (WeatherAlertEventKind.Marine, "marine", "Marine"),
            (WeatherAlertEventKind.Avalanche, "avalanche", "Avalanche"),
            (WeatherAlertEventKind.CivilEmergency, "civil_emergency", "Civil Emergency"),
            (WeatherAlertEventKind.Test, "test", "Test"),
            (WeatherAlertEventKind.General, "general", "General"),
        ];

        /// <summary>The six alert levels: the level id, the map icon state key and the name.</summary>
        public static readonly IReadOnlyList<(short LevelId, string Key, string Name)> Levels =
        [
            (WeatherAlertLevel.Emergency, "emergency", "Emergency"),
            (WeatherAlertLevel.Warning, "warning", "Warning"),
            (WeatherAlertLevel.Watch, "watch", "Watch"),
            (WeatherAlertLevel.Advisory, "advisory", "Advisory"),
            (WeatherAlertLevel.Statement, "statement", "Statement"),
            (WeatherAlertLevel.Other, "other", "Other"),
        ];
    }
}
