namespace db_model.WeatherAlerts
{
    /// <summary>
    /// The nearby distances seeded with the nearby zone feature. PLACEHOLDERS: the values are a first guess to be tuned by the product owner
    /// (change them in the table; a feeder housekeeping step rebuilds the zones of active alerts whose distance changed). Kinds that are not
    /// listed (Flood, Freeze, Heat, Smoke, ...) deliberately have no nearby zone. The ids are fixed forever; add rules at the end of a new migration.
    /// </summary>
    public static class WeatherAlertNearbyRuleSeed
    {
        public sealed record Row(int Id, short EventKindId, short? LevelId, int DistanceM);

        public static readonly IReadOnlyList<Row> Rows =
        [
            new(1, WeatherAlertEventKind.Tornado, WeatherAlertLevel.Emergency, 40000),
            new(2, WeatherAlertEventKind.Tornado, WeatherAlertLevel.Warning, 40000),
            new(3, WeatherAlertEventKind.SevereThunderstorm, WeatherAlertLevel.Warning, 40000),
            new(4, WeatherAlertEventKind.Hurricane, WeatherAlertLevel.Emergency, 40000),
            new(5, WeatherAlertEventKind.Hurricane, WeatherAlertLevel.Warning, 40000),
            new(6, WeatherAlertEventKind.WinterStorm, WeatherAlertLevel.Warning, 30000),
            new(7, WeatherAlertEventKind.Wind, WeatherAlertLevel.Warning, 25000),
            new(8, WeatherAlertEventKind.Dust, WeatherAlertLevel.Warning, 25000),
        ];
    }
}
