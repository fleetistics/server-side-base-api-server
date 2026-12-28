using System.ComponentModel.DataAnnotations;
using api_server.Auth.Dto;

namespace api_server.Mfa
{
    /// <summary>The 202 answer of a login that needs a code (spec 6.1). No tokens, no cookies come with it.</summary>
    public class MfaChallengeResponseData
    {
        public bool MfaRequired { get; set; } = true;
        public required string ChallengeId { get; set; }
        public string Method { get; set; } = "email";
        public string? MaskedEmail { get; set; }
        public int ExpiresInSeconds { get; set; }
        public int ResendAvailableInSeconds { get; set; }
        /// <summary>How many days a trusted device skips the code; 0 means a code at every sign-in.</summary>
        public int RememberDeviceDays { get; set; }
    }

    /// <summary>The normal login answer, plus the new trusted-device token for the app (the portal gets it as a cookie). Null (and absent from the browser's view) otherwise.</summary>
    public class MfaLoginResponseData : LoginResponseData
    {
        public string? TrustedDeviceToken { get; set; }
    }

    public class MfaVerifyRequestData
    {
        // Identifiers and the code are short; longer input is refused (400) before any lookup.
        [Required, MaxLength(64)]
        public required string ChallengeId { get; set; }

        [Required, MaxLength(16)]
        public required string Code { get; set; }

        /// <summary>The client secret whose SHA-256 was sent as <c>PkceChallenge</c> at login.</summary>
        [Required, MaxLength(64)]
        public required string Secret { get; set; }

        public bool? RememberDevice { get; set; }
    }

    public class MfaResendRequestData
    {
        [Required, MaxLength(64)]
        public required string ChallengeId { get; set; }

        [Required, MaxLength(64)]
        public required string Secret { get; set; }
    }

    public class MfaResendResponseData
    {
        public int ExpiresInSeconds { get; set; }
        public int ResendAvailableInSeconds { get; set; }
    }

    // ---- profile (spec 6.4) ---------------------------------------------------------------------

    public class MfaProfileStatusData
    {
        public bool IsMfaEnabled { get; set; }
        public string Method { get; set; } = "email";
        public string? MaskedEmail { get; set; }
        public bool IsEmailVerified { get; set; }
    }

    public class MfaProfileStartResponseData
    {
        public required string ChallengeId { get; set; }
        public string? MaskedEmail { get; set; }
        public int ExpiresInSeconds { get; set; }
    }

    public class MfaConfirmRequestData
    {
        [Required, MaxLength(64)]
        public required string ChallengeId { get; set; }

        [Required, MaxLength(16)]
        public required string Code { get; set; }
    }

    public class TrustedDeviceData
    {
        public int Id { get; set; }
        public required string Name { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastUsedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public bool IsCurrent { get; set; }
    }
}
