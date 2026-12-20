namespace db_model.WeatherAlerts
{
    /// <summary>
    /// How far around an alert's area a vehicle still counts as "in reach", by the hazard (<see cref="EventKindId"/>) and the seriousness
    /// (<see cref="LevelId"/>): the feeder buffers the area by <see cref="DistanceM"/> and keeps the result as <see cref="WeatherAlertNearbyPart"/>.
    /// A row with a level wins over the row of the same kind with a null level. No row, or <see cref="DistanceM"/> 0, means no nearby zone
    /// (the alert only matches inside its area, as before). Global for all companies. The seeded distances are placeholders to be tuned
    /// (<see cref="WeatherAlertNearbyRuleSeed"/>).
    /// </summary>
    public class WeatherAlertNearbyRule
    {
        public int Id { get; set; }
        public short EventKindId { get; set; }
        /// <summary>Null = any level of the kind (a row for the exact level wins).</summary>
        public short? LevelId { get; set; }
        /// <summary>Metres around the area; 0 = no nearby zone.</summary>
        public int DistanceM { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
