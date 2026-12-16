namespace db_model.WeatherAlerts
{
    /// <summary>
    /// A provider's name for a product ("Tornado Warning", "wind", ...). An open list: the feeder creates a row the first time it sees
    /// a name (kind General, level from the name's last word) and an administrator maps it to a kind later. Unique by provider and name,
    /// compared case-insensitively. The NWS and ECCC names known at the time of the migration are seeded.
    /// </summary>
    public class WeatherAlertEventType
    {
        public int Id { get; set; }
        /// <summary><see cref="WeatherAlertProvider"/> value.</summary>
        public short ProviderId { get; set; }
        /// <summary>The provider's own name, trimmed.</summary>
        public string Name { get; set; } = default!;
        public short EventKindId { get; set; } = WeatherAlertEventKind.General;
        /// <summary>
        /// The level used when a message does not state one (<see cref="WeatherAlertLevel"/> value). Filled from the name's last word
        /// ("... Warning" is Warning) when the row is created; an administrator can change it.
        /// </summary>
        public short DefaultLevelId { get; set; } = WeatherAlertLevel.Other;
        public DateTime LatestUpdate { get; set; }
    }
}
