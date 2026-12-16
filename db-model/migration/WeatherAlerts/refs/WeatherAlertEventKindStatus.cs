namespace db_model.WeatherAlerts
{
    /// <summary>Whether an event kind is offered (<see cref="WeatherAlertEventKind.StatusId"/>). Archived is final: nothing new is mapped to it.</summary>
    public class WeatherAlertEventKindStatus
    {
        public const short Active = 1;
        public const short Archived = 2;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
