using api_server.Auth;
using api_server.Auth.Dto;
using api_server.Controllers.Auth.Dto;
using api_server.Controllers.Base;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace api_server.Mfa
{
    /// <summary>
    /// The second step of a login that needed a code (spec 4.3, 4.4, 6.2, 6.3). Anonymous: the caller has no session yet; what proves
    /// the right to try is the challenge id plus the client secret. The "mfa" rate-limit bucket is per IP, separate from "login".
    /// </summary>
    public class MfaAuthController(MfaChallengeService mfa, AuthService authService, TokenService tokenService, IOptions<MfaOptions> mfaOptions) : AuthAPIController
    {
        [HttpPost("/api/auth_cookie/mfa/verify")]
        [AllowAnonymous]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(typeof(LoginResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        public Task<IActionResult> VerifyCookie([FromBody] MfaVerifyRequestData request, CancellationToken cancellationToken) =>
            VerifyCommon(request, useCookie: true, cancellationToken);

        [HttpPost("/api/auth/mfa/verify")]
        [AllowAnonymous]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(typeof(MfaLoginResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        public Task<IActionResult> VerifyApp([FromBody] MfaVerifyRequestData request, CancellationToken cancellationToken) =>
            VerifyCommon(request, useCookie: false, cancellationToken);

        [HttpPost("/api/auth_cookie/mfa/resend")]
        [AllowAnonymous]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(typeof(MfaResendResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public Task<IActionResult> ResendCookie([FromBody] MfaResendRequestData request, CancellationToken cancellationToken) =>
            ResendCommon(request, cancellationToken);

        [HttpPost("/api/auth/mfa/resend")]
        [AllowAnonymous]
        [EnableRateLimiting("mfa")]
        [ProducesResponseType(typeof(MfaResendResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public Task<IActionResult> ResendApp([FromBody] MfaResendRequestData request, CancellationToken cancellationToken) =>
            ResendCommon(request, cancellationToken);

        private async Task<IActionResult> VerifyCommon(MfaVerifyRequestData request, bool useCookie, CancellationToken cancellationToken)
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
            var verified = await mfa.VerifyLoginAsync(request.ChallengeId, request.Code, request.Secret, request.RememberDevice ?? false, ip, cancellationToken);
            if (verified.Status == MfaCheckStatus.RateLimited)
            {
                return Fail(StatusCodes.Status429TooManyRequests, "mfa_too_many_attempts", "Too many wrong codes. Try again later.")
                    .WithExtension("RetryAfterSeconds", MfaHttp.Seconds(verified.RetryAfter));
            }
            if (verified.Status != MfaCheckStatus.Ok || verified.Pending is null)
            {
                return InvalidAnswer();
            }

            var (status, result) = await authService.CompleteMfaLoginAsync(verified.UserId, verified.Pending, verified.Device, ip, cancellationToken);
            if (status == LoginStatus.GpsDeviceFromAnotherUser)
            {
                // Only after the password and the code were right, so it reveals nothing to a stranger. The code keeps the value login uses.
                return Fail(StatusCodes.Status409Conflict, "gps_device_belongs_to_another_user", "This device is registered to another user.");
            }
            if (status != LoginStatus.Success || result is null)
            {
                return InvalidAnswer();
            }

            if (useCookie)
            {
                Response.Cookies.Append(tokenService.RefreshCookieName, result.CompositeCookieKey,
                    tokenService.BuildRefreshCookieOptions(Request.IsHttps, result.CookieExpiresUtc));
                if (verified.Device is not null)
                {
                    MfaHttp.SetTrustedDeviceCookie(Response, Request, tokenService, mfaOptions.Value, verified.Device.Token);
                }
                return Ok(new LoginResponseData
                {
                    AccessToken = result.AccessToken,
                    UserSessionInfo = new UserSessionInfoDto { UserId = result.UserId },
                });
            }
            return Ok(new MfaLoginResponseData
            {
                SessionKey = result.SessionKey,
                RotationCounter = result.RotationCounter,
                SessionSign = result.SessionSign,
                AccessToken = result.AccessToken,
                TrustedDeviceToken = verified.Device?.Token,
                UserSessionInfo = new UserSessionInfoDto { UserId = result.UserId, CompanyId = result.CompanyId },
            });
        }

        private async Task<IActionResult> ResendCommon(MfaResendRequestData request, CancellationToken cancellationToken)
        {
            var resent = await mfa.ResendAsync(request.ChallengeId, request.Secret, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
            return resent.Status switch
            {
                MfaResendStatus.Sent => Ok(new MfaResendResponseData { ExpiresInSeconds = resent.ExpiresInSeconds, ResendAvailableInSeconds = resent.ResendAvailableInSeconds }),
                MfaResendStatus.Cooldown => Fail(StatusCodes.Status429TooManyRequests, "mfa_resend_cooldown", "A new code was sent a moment ago. Wait before asking again.")
                    .WithExtension("ResendAvailableInSeconds", resent.ResendAvailableInSeconds),
                MfaResendStatus.SendLimited => Fail(StatusCodes.Status429TooManyRequests, "mfa_send_limited", "Too many codes were sent. Try again later.")
                    .WithExtension("RetryAfterSeconds", MfaHttp.Seconds(resent.RetryAfter)),
                MfaResendStatus.NoAddress or MfaResendStatus.SendFailed => Fail(StatusCodes.Status503ServiceUnavailable, "mfa_send_failed", "The code could not be sent. Try again later."),
                _ => InvalidAnswer(),
            };
        }

        /// <summary>The one answer for every reason a challenge or a code is refused, so nothing says which check failed.</summary>
        private ObjectResult InvalidAnswer() => Fail(StatusCodes.Status401Unauthorized, "mfa_invalid", "The code is not valid or has expired.");
    }
}
