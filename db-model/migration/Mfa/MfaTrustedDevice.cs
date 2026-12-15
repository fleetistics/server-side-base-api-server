namespace db_model.Mfa
{
    /// <summary>
    /// A browser or app the user chose to trust, so logins from it skip the code until <see cref="ExpirationDate"/>.
    /// Not company-scoped: it belongs to a user and is always reached through <see cref="UserId"/>.
    /// </summary>
    public class MfaTrustedDevice
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        /// <summary>
        /// SHA-256 of the device token (32 bytes). The token (256 random bits) is shown to the client once and rotated on each use.
        /// Must never be mapped into a DTO, logged or returned by an API.
        /// </summary>
        public required byte[] TokenHash { get; set; }

        /// <summary>Shown in the device list, built from the client info, e.g. "Android app 2.4.1".</summary>
        public string Name { get; set; } = default!;

        /// <summary>The session source the device was trusted for (portal or app): <c>UserSessionSource</c> in exs.modelCommons.</summary>
        public short SessionSourceId { get; set; }

        /// <summary>UTC. Set once on insert.</summary>
        public DateTime CreationDate { get; set; }

        /// <summary>UTC. The last login that used the token.</summary>
        public DateTime LastUsedDate { get; set; }

        /// <summary>UTC. Last code entry + the trusted-device lifetime. Fixed, not sliding.</summary>
        public DateTime ExpirationDate { get; set; }

        /// <summary>UTC. Set when the user, a password reset or an MFA change revoked the device; the row is then final.</summary>
        public DateTime? RevokedDate { get; set; }

        /// <summary>Optimistic concurrency token: a second login using the same token at the same moment loses.</summary>
        public DateTime LatestUpdate { get; set; }
    }
}
