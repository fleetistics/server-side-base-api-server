namespace db_model.Mfa
{
    /// <summary>What a <see cref="MfaChallenge"/> is for (<see cref="MfaChallenge.KindId"/>).</summary>
    public class MfaChallengeKind
    {
        /// <summary>A code asked for when a session is created (portal_login, app_login, app_auto_login). Needs the client secret.</summary>
        public const short Login = 1;
        /// <summary>A code that proves the mailbox works before MFA is switched on (profile, authenticated caller).</summary>
        public const short EnableMfa = 2;
        /// <summary>A code asked for before MFA is switched off (profile, authenticated caller).</summary>
        public const short DisableMfa = 3;
        /// <summary>A code that proves the caller's own address is theirs, without switching anything on (profile, authenticated caller).</summary>
        public const short ConfirmEmail = 4;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
