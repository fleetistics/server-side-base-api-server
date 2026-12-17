namespace db_model.WeatherAlerts
{
    /// <summary>
    /// One message exactly as a provider sent it (a CAP message, an NWS feature, an OpenWeather push). Every message is stored, also the
    /// ones that change nothing (a test, a duplicate source), so a decision can be audited. Seen again (same provider and id) means ignored.
    /// High volume: NWS alone is some thousands of messages a day with 2-5 KB payloads; the feeder deletes rows older than
    /// <c>WeatherAlerts:Retention:MessagesDays</c> (90 days), by <see cref="ReceivedDate"/> (indexed).
    /// </summary>
    public class WeatherAlertMessage
    {
        public long Id { get; set; }
        /// <summary><see cref="WeatherAlertProvider"/> value.</summary>
        public short ProviderId { get; set; }
        /// <summary>The provider's id of the message (NWS properties.id, CAP identifier, OpenWeather alert.id). Unique together with the provider.</summary>
        public string ProviderMessageId { get; set; } = default!;
        /// <summary>The chain this message belongs to; null for a message that created or changed no chain (not Actual, Ack, Error, unusable).</summary>
        public int? WeatherAlertId { get; set; }
        /// <summary><see cref="WeatherAlertMessageType"/> value.</summary>
        public short MessageTypeId { get; set; }
        /// <summary><see cref="WeatherAlertStatus"/> value.</summary>
        public short StatusId { get; set; }
        public DateTime SentDate { get; set; }
        /// <summary>The message ids this message refers to, as the provider wrote them (space or comma separated).</summary>
        public string? References { get; set; }
        /// <summary>The raw message text (JSON or XML). Unbounded on purpose: it is the audit copy.</summary>
        public string Payload { get; set; } = default!;
        public DateTime ReceivedDate { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
