namespace db_model.Mfa
{
    /// <summary>What happened (<see cref="MfaEvent.TypeId"/>). The per-user limits count CodeSent and CodeFailed events.</summary>
    public class MfaEventType
    {
        /// <summary>A challenge was created.</summary>
        public const short ChallengeIssued = 1;
        /// <summary>A code email was queued (first send or resend). Counted by the hourly send limit.</summary>
        public const short CodeSent = 2;
        /// <summary>The email could not be queued (transport off, template missing).</summary>
        public const short SendFailed = 3;
        /// <summary>A wrong code or wrong client secret. Counted by the hourly and daily failure limits.</summary>
        public const short CodeFailed = 4;
        /// <summary>A challenge ran out of attempts and was invalidated.</summary>
        public const short Locked = 5;
        /// <summary>A code was sent again for the same challenge.</summary>
        public const short Resent = 6;
        /// <summary>A code was accepted.</summary>
        public const short Succeeded = 7;
        public const short DeviceTrusted = 8;
        public const short DeviceRevoked = 9;
        public const short MfaEnabled = 10;
        public const short MfaDisabled = 11;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
