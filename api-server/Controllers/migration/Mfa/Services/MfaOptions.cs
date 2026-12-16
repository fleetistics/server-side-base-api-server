namespace api_server.Mfa
{
    /// <summary>
    /// Bound from the "Mfa" configuration section (spec 3). Every number has a floor, so a bad setting cannot switch a limit off by accident
    /// (0 or a negative value falls back to the minimum, never to "unlimited").
    /// </summary>
    public class MfaOptions
    {
        /// <summary>Kill switch: false means the flag on the user is ignored and every login behaves as before MFA.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Digits in the code. Kept between 4 and 10.</summary>
        public int CodeLength { get; set; } = 6;

        public int CodeLifetimeMinutes { get; set; } = 10;

        /// <summary>Verify requests counted per challenge, resends included.</summary>
        public int MaxAttempts { get; set; } = 5;

        public int ResendCooldownSeconds { get; set; } = 60;

        /// <summary>Code emails per user in any 60 minutes, all kinds and resends together.</summary>
        public int MaxSendsPerHour { get; set; } = 5;

        /// <summary>Wrong codes per user in any 60 minutes.</summary>
        public int MaxFailuresPerHour { get; set; } = 10;

        /// <summary>Wrong codes per user in any 24 hours.</summary>
        public int MaxFailuresPerDay { get; set; } = 30;

        public int TrustedDeviceLifetimeDays { get; set; } = 30;

        /// <summary>How long <c>mfa_event</c> rows are kept.</summary>
        public int EventRetentionDays { get; set; } = 90;

        /// <summary>
        /// The secret behind the code hashes. Leave empty to derive it from <c>Jwt:SigningKey</c> (the same approach as the refresh key in
        /// <c>TokenService</c>); set it only to decouple the two.
        /// </summary>
        public string? KeySecret { get; set; }

        public int CodeLengthDigits => Math.Clamp(CodeLength, 4, 10);
        public TimeSpan CodeLifetime => TimeSpan.FromMinutes(Math.Max(1, CodeLifetimeMinutes));
        public int MaxAttemptsPerChallenge => Math.Max(1, MaxAttempts);
        public TimeSpan ResendCooldown => TimeSpan.FromSeconds(Math.Max(0, ResendCooldownSeconds));
        public int SendsPerHourLimit => Math.Max(1, MaxSendsPerHour);
        public int FailuresPerHourLimit => Math.Max(1, MaxFailuresPerHour);
        public int FailuresPerDayLimit => Math.Max(1, MaxFailuresPerDay);
        public TimeSpan TrustedDeviceLifetime => TimeSpan.FromDays(Math.Max(1, TrustedDeviceLifetimeDays));
        public TimeSpan EventRetention => TimeSpan.FromDays(Math.Max(1, EventRetentionDays));

        /// <summary>The window of the hourly limits.</summary>
        public static readonly TimeSpan HourWindow = TimeSpan.FromHours(1);

        /// <summary>The window of the daily failure limit.</summary>
        public static readonly TimeSpan DayWindow = TimeSpan.FromHours(24);
    }
}
