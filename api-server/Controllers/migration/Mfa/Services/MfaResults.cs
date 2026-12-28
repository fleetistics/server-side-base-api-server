using api_server.Auth.Dto;

namespace api_server.Mfa
{
    /// <summary>
    /// What a login needs once the code is accepted, kept on the challenge so the verify request does not repeat it (spec 2.2). Stored as
    /// JSON in <c>mfa_challenge.PendingLogin</c>; it carries the client info (with the client IP), so it is personal data.
    /// </summary>
    public sealed record MfaPendingLogin(short UserSessionSourceId, bool RememberMe, string? GpsDeviceSerial, ClientSideInfo ClientSideInfo)
    {
        /// <summary>The address the code went to. Absent on challenges made before it was kept.</summary>
        public string? CodeSentTo { get; init; }
    }

    // ---- starting a challenge (login, enable, disable) ---------------------------------------

    public enum MfaStartStatus
    {
        /// <summary>The challenge exists and its code email is queued and saved.</summary>
        Started,
        /// <summary>The user's hourly send limit is reached (<see cref="MfaStartResult.RetryAfter"/>). Nothing was written.</summary>
        SendLimited,
        /// <summary>The user has no usable email address. Nothing was written but an audit event.</summary>
        NoAddress,
        /// <summary>The email could not be queued (transport off, template missing). Nothing was written but an audit event.</summary>
        SendFailed,
        /// <summary>Profile flows only: the user does not exist or is not active.</summary>
        NotAllowed,
        /// <summary>Enable only: <c>IsEmailVerified</c> is not true.</summary>
        EmailNotVerified,
        /// <summary>Profile flows only: MFA is already on (enable) or already off (disable).</summary>
        AlreadyInState,
    }

    /// <param name="ChallengeId">The plain challenge id: it exists only here and is never stored (spec 4.1). Null unless Started.</param>
    public sealed record MfaStartResult(
        MfaStartStatus Status,
        string? ChallengeId = null,
        string? MaskedEmail = null,
        int ExpiresInSeconds = 0,
        int ResendAvailableInSeconds = 0,
        TimeSpan? RetryAfter = null,
        int RememberDeviceDays = 0);

    // ---- checking a code (verify login, confirm enable/disable) ------------------------------

    public enum MfaCheckStatus
    {
        /// <summary>The code was right and the challenge is consumed.</summary>
        Ok,
        /// <summary>Anything else: unknown, expired, consumed, invalidated or locked challenge, wrong code, wrong secret, a user who is no longer eligible. One answer, so nothing says which.</summary>
        Invalid,
        /// <summary>The user's failure budget is used up (<c>RetryAfter</c>).</summary>
        RateLimited,
    }

    /// <summary>A trusted device the caller has to hand to the client: the plain token exists only here and is never stored.</summary>
    public sealed record MfaIssuedDevice(int DeviceId, string Token);

    /// <param name="Pending">Set when Ok: the login context to create the session from.</param>
    /// <param name="Device">Set when Ok and the user asked to trust the device.</param>
    public sealed record MfaVerifyResult(
        MfaCheckStatus Status,
        TimeSpan? RetryAfter = null,
        int UserId = 0,
        MfaPendingLogin? Pending = null,
        MfaIssuedDevice? Device = null);

    public sealed record MfaConfirmResult(MfaCheckStatus Status, TimeSpan? RetryAfter = null);

    // ---- resend --------------------------------------------------------------------------------

    public enum MfaResendStatus
    {
        Sent,
        /// <summary>Unknown, finished or spent challenge, or a wrong client secret: the uniform answer.</summary>
        Invalid,
        /// <summary>Too soon after the last send, or a parallel request changed the challenge first (<c>ResendAvailableInSeconds</c>).</summary>
        Cooldown,
        /// <summary>The hourly send limit is reached (<c>RetryAfter</c>).</summary>
        SendLimited,
        NoAddress,
        SendFailed,
    }

    public sealed record MfaResendResult(
        MfaResendStatus Status,
        int ExpiresInSeconds = 0,
        int ResendAvailableInSeconds = 0,
        TimeSpan? RetryAfter = null);

    // ---- trusted devices -----------------------------------------------------------------------

    /// <summary>A trusted device that matched at login and whose token was rotated: the client must store <c>NewToken</c> in place of the old one.</summary>
    public sealed record MfaDeviceUse(int DeviceId, string NewToken);

    public sealed record MfaDeviceInfo(int Id, string Name, DateTime CreationDate, DateTime LastUsedDate, DateTime ExpirationDate, bool IsCurrent);

    // ---- what a login returns besides the session ----------------------------------------------

    /// <summary>The MFA side of a login answer: the challenge to show (when a code is needed) and the rotated trusted-device token (when a trusted device was used).</summary>
    public sealed record MfaLoginExtra(MfaStartResult? Start = null, string? TrustedDeviceToken = null);

    /// <summary>What the profile screen shows about MFA.</summary>
    public sealed record MfaProfileStatus(bool IsMfaEnabled, bool IsEmailVerified, string? MaskedEmail);
}
