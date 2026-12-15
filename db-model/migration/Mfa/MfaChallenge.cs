namespace db_model.Mfa
{
    /// <summary>
    /// One code challenge: a login, or enabling or disabling MFA. Rows are short-lived (cleanup deletes them after a day).
    /// Not company-scoped: it belongs to a user, whose company can change; it is always reached through <see cref="UserId"/>.
    /// Every secret here is a hash and must never be mapped into a DTO, logged or returned by an API.
    /// </summary>
    public class MfaChallenge
    {
        /// <summary>
        /// SHA-256 of the challenge id (32 bytes), the primary key instead of an int Id: the plain id (256 random bits) exists only in
        /// the response that created it, and random 256-bit values cannot collide (same idea as <c>UserPasswordResetKey.KeyHash</c>).
        /// </summary>
        public required byte[] ChallengeIdHash { get; set; }

        public int UserId { get; set; }

        /// <summary>FK to <see cref="MfaChallengeKind"/>.</summary>
        public short KindId { get; set; }

        /// <summary>FK to <see cref="MfaMethodType"/>.</summary>
        public short MethodId { get; set; }

        /// <summary>HMAC-SHA256(server key, ChallengeIdHash || code), 32 bytes. The code itself is never stored.</summary>
        public required byte[] CodeHash { get; set; }

        /// <summary>SHA-256 of the client secret S (32 bytes). Set for Login challenges, null otherwise.</summary>
        public byte[]? PkceHash { get; set; }

        /// <summary>
        /// Login only: JSON of what the session needs once the code is accepted (session source, remember-me, GPS device serial,
        /// client info). Never filtered on, so jsonb is fine. Contains the client IP in the platform details: personal data.
        /// </summary>
        public string? PendingLogin { get; set; }

        /// <summary>The client IP when the challenge was created, for audit. Personal data.</summary>
        public string? ClientIp { get; set; }

        /// <summary>Verify requests counted on this challenge. Not reset by a resend.</summary>
        public short Attempts { get; set; }

        /// <summary>Resends of this challenge, for audit. The send limit is per user, counted from <see cref="MfaEvent"/>.</summary>
        public short ResendCount { get; set; }

        /// <summary>UTC. Set once on insert.</summary>
        public DateTime CreationDate { get; set; }

        /// <summary>UTC. When the current code was sent; the resend cooldown counts from here.</summary>
        public DateTime LastSentDate { get; set; }

        /// <summary>UTC. LastSentDate + the code lifetime.</summary>
        public DateTime ExpirationDate { get; set; }

        /// <summary>UTC. Set when a code was accepted; the challenge is then final.</summary>
        public DateTime? ConsumedDate { get; set; }

        /// <summary>UTC. Set on lockout or when a newer challenge replaces this one; the challenge is then final.</summary>
        public DateTime? InvalidatedDate { get; set; }

        /// <summary>Optimistic concurrency token: never turn it off for this table (spec 4.9).</summary>
        public DateTime LatestUpdate { get; set; }
    }
}
