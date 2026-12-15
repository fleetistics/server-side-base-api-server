namespace db_model.Mfa
{
    /// <summary>How the second factor is delivered (<see cref="MfaChallenge.MethodId"/>).</summary>
    public class MfaMethodType
    {
        /// <summary>A code sent to the user's email address.</summary>
        public const short Email = 1;
        // Totp = 2 is planned (authenticator app); not used yet.

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
