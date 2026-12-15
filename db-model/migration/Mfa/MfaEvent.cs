namespace db_model.Mfa
{
    /// <summary>
    /// Append-only audit of MFA activity, and the source of the per-user limits (sends and failures per hour and day).
    /// Growth: a few rows per login of a flagged user; retention <c>Mfa:EventRetention</c> (default 90 days), deleted by the MFA
    /// cleanup service using the (UserId, TypeId, CreationDate) index. No partitioning needed.
    /// Not company-scoped: reached through <see cref="UserId"/>.
    /// </summary>
    public class MfaEvent
    {
        public long Id { get; set; }

        /// <summary>Null when no user is known. The row outlives the user link (SetNull): it is an audit record.</summary>
        public int? UserId { get; set; }

        /// <summary>FK to <see cref="MfaEventType"/>.</summary>
        public short TypeId { get; set; }

        /// <summary>
        /// SHA-256 of the challenge id, when the event belongs to one. No FK: challenge rows are cleaned up long before events.
        /// Must never be mapped into a DTO, logged or returned by an API.
        /// </summary>
        public byte[]? ChallengeIdHash { get; set; }

        /// <summary>Client IP. Personal data.</summary>
        public string? Ip { get; set; }

        /// <summary>UTC. Set once on insert; the limits count events by this time.</summary>
        public DateTime CreationDate { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
