using api_server.Controllers.Base;
using db_model.Mfa;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace api_server.Mfa
{
    /// <summary>
    /// The caller's own MFA settings and trusted devices (spec 4.6, 4.7, 6.4). Every route is under /api/users/me, so it only ever acts on the
    /// signed-in user (id and session come from the access token). Enabling and disabling need a code sent to the user's email.
    /// </summary>
    public class MyMfaController(MfaChallengeService mfa, TrustedDeviceService devices) : AuthAPIController
    {
        private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

        [HttpGet("/api/users/me/mfa")]
        [ProducesResponseType(typeof(MfaProfileStatusData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetStatus(CancellationToken cancellationToken)
        {
            var status = await mfa.GetProfileAsync(UserId, cancellationToken);
            if (status is null)
            {
                return Fail(StatusCodes.Status404NotFound, "UserNotFound", "User not found.");
            }
            return Ok(new MfaProfileStatusData { IsMfaEnabled = status.IsMfaEnabled, IsEmailVerified = status.IsEmailVerified, MaskedEmail = status.MaskedEmail });
        }

        [HttpPost("/api/users/me/mfa/enable/start")]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(typeof(MfaProfileStartResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public Task<IActionResult> EnableStart(CancellationToken cancellationToken) => StartCommon(MfaChallengeKind.EnableMfa, cancellationToken);

        [HttpPost("/api/users/me/mfa/disable/start")]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(typeof(MfaProfileStartResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public Task<IActionResult> DisableStart(CancellationToken cancellationToken) => StartCommon(MfaChallengeKind.DisableMfa, cancellationToken);

        [HttpPost("/api/users/me/mfa/enable/confirm")]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        public Task<IActionResult> EnableConfirm([FromBody] MfaConfirmRequestData request, CancellationToken cancellationToken) =>
            ConfirmCommon(MfaChallengeKind.EnableMfa, request, cancellationToken);

        [HttpPost("/api/users/me/mfa/disable/confirm")]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        public Task<IActionResult> DisableConfirm([FromBody] MfaConfirmRequestData request, CancellationToken cancellationToken) =>
            ConfirmCommon(MfaChallengeKind.DisableMfa, request, cancellationToken);

        /// <summary>Sends a code to the caller's address to confirm it is theirs. 409 when it is confirmed already.</summary>
        [HttpPost("/api/users/me/mfa/email/start")]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(typeof(MfaProfileStartResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public Task<IActionResult> EmailStart(CancellationToken cancellationToken) => StartCommon(MfaChallengeKind.ConfirmEmail, cancellationToken);

        [HttpPost("/api/users/me/mfa/email/confirm")]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        public async Task<IActionResult> EmailConfirm([FromBody] MfaConfirmRequestData request, CancellationToken cancellationToken) =>
            ConfirmAnswer(await mfa.ConfirmEmailAsync(UserId, request.ChallengeId, request.Code, ClientIp, cancellationToken));

        [HttpGet("/api/users/me/trusted-devices")]
        [ProducesResponseType(typeof(List<TrustedDeviceData>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ListDevices(CancellationToken cancellationToken)
        {
            var list = await devices.ListAsync(UserId, SessionId, cancellationToken);
            return Ok(list.Select(d => new TrustedDeviceData
            {
                Id = d.Id,
                Name = d.Name,
                CreatedAt = d.CreationDate,
                LastUsedAt = d.LastUsedDate,
                ExpiresAt = d.ExpirationDate,
                IsCurrent = d.IsCurrent,
            }).ToList());
        }

        [HttpDelete("/api/users/me/trusted-devices/{deviceId:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<IActionResult> RevokeDevice([FromRoute] int deviceId, CancellationToken cancellationToken)
        {
            // Only the caller's own devices match, so another user's id is answered like an unknown one.
            if (!await devices.RevokeAsync(UserId, deviceId, ClientIp, cancellationToken))
            {
                return Fail(StatusCodes.Status404NotFound, "TrustedDeviceNotFound", "Trusted device not found.");
            }
            return NoContent();
        }

        [HttpDelete("/api/users/me/trusted-devices")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> RevokeAllDevices(CancellationToken cancellationToken)
        {
            await devices.ForgetAllAsync(UserId, ClientIp, cancellationToken);
            return NoContent();
        }

        private async Task<IActionResult> StartCommon(short kind, CancellationToken cancellationToken)
        {
            var started = await mfa.StartProfileAsync(UserId, kind, ClientIp, cancellationToken);
            return started.Status switch
            {
                MfaStartStatus.Started => Ok(new MfaProfileStartResponseData { ChallengeId = started.ChallengeId!, MaskedEmail = started.MaskedEmail, ExpiresInSeconds = started.ExpiresInSeconds }),
                MfaStartStatus.EmailNotVerified => Fail(StatusCodes.Status409Conflict, "mfa_email_not_verified", "The email address is not verified."),
                MfaStartStatus.AlreadyInState when kind == MfaChallengeKind.ConfirmEmail => Fail(StatusCodes.Status409Conflict, "mfa_email_already_verified", "The email address is already confirmed."),
                MfaStartStatus.AlreadyInState => Fail(StatusCodes.Status409Conflict, kind == MfaChallengeKind.EnableMfa ? "mfa_already_enabled" : "mfa_already_disabled",
                    kind == MfaChallengeKind.EnableMfa ? "Two-step verification is already on." : "Two-step verification is already off."),
                MfaStartStatus.SendLimited => Fail(StatusCodes.Status429TooManyRequests, "mfa_send_limited", "Too many codes were sent. Try again later.")
                    .WithExtension("RetryAfterSeconds", MfaHttp.Seconds(started.RetryAfter)),
                MfaStartStatus.NoAddress or MfaStartStatus.SendFailed => Fail(StatusCodes.Status503ServiceUnavailable, "mfa_send_failed", "The code could not be sent. Try again later."),
                _ => Fail(StatusCodes.Status404NotFound, "UserNotFound", "User not found."),
            };
        }

        private async Task<IActionResult> ConfirmCommon(short kind, MfaConfirmRequestData request, CancellationToken cancellationToken) =>
            ConfirmAnswer(await mfa.ConfirmProfileAsync(UserId, kind, request.ChallengeId, request.Code, SessionId, ClientIp, cancellationToken));

        private IActionResult ConfirmAnswer(MfaConfirmResult confirmed)
        {
            return confirmed.Status switch
            {
                MfaCheckStatus.Ok => NoContent(),
                MfaCheckStatus.RateLimited => Fail(StatusCodes.Status429TooManyRequests, "mfa_too_many_attempts", "Too many wrong codes. Try again later.")
                    .WithExtension("RetryAfterSeconds", MfaHttp.Seconds(confirmed.RetryAfter)),
                _ => Fail(StatusCodes.Status401Unauthorized, "mfa_invalid", "The code is not valid or has expired."),
            };
        }
    }
}
