namespace db_model.WeatherAlerts
{
    /// <summary>
    /// What OpenWeather pushed, stored unchanged the moment it arrived (the endpoint does not parse). The feeder reads the unprocessed
    /// rows, parses them and marks them processed. A queue with history: processed rows are deleted by the feeder's retention
    /// (<c>WeatherAlerts:Retention:MessagesDays</c>).
    /// </summary>
    public class WeatherAlertInbox
    {
        public long Id { get; set; }
        public DateTime ReceivedDate { get; set; }
        /// <summary>The request body exactly as received. Unbounded on purpose (limited to 256 KB by the endpoint).</summary>
        public string Body { get; set; } = default!;
        /// <summary><see cref="WeatherAlertInboxSource"/> value.</summary>
        public short SourceId { get; set; }
        /// <summary>Null while waiting for the feeder.</summary>
        public DateTime? ProcessedDate { get; set; }
        /// <summary>Why a body could not be used (not JSON, no alert id, ...); null when it was fine. Processed all the same, so it is not retried forever.</summary>
        public string? Error { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
