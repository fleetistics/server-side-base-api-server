using api_server.Auth;
using api_server.Auth.Dto;
using api_server.Controllers.Auth.Dto;
using api_server.Controllers.Base;
using api_server.Mfa;
using db_model.UserManagement;
using exs.modelCommons.UserManagement;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace api_server.Controllers.Auth
{
    // Inherits AuthAPIController (not just BaseAPIController) even though most
    // actions here are anonymous: the class-level [Authorize] it carries is the
    // secure-by-default posture used everywhere else in the API — a future
    // action added here without an explicit [AllowAnonymous] fails closed
    // instead of silently becoming public, same as every other controller.
    public class AuthController(AuthService authService, TokenService tokenService, IOptions<MfaOptions> mfaOptions) : AuthAPIController
    {
        
        [HttpPost("/api/auth_cookie/portal_login")]
        [AllowAnonymous]
        [EnableRateLimiting("login")] // brute-force guard; policy defined in Program.cs
        [ProducesResponseType(typeof(LoginResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(MfaChallengeResponseData), StatusCodes.Status202Accepted)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public Task<IActionResult> PortalLogin([FromBody] LoginRequestData request, CancellationToken cancellationToken) =>
            LoginCommon(request, UserSessionSource.Login_Portal, useCookie: true, autoLoginMode:false, cancellationToken);

        // No cookie here: the app keeps the key in its own secure storage and gets it in the body.
        [HttpPost("/api/auth/app_login")]
        [AllowAnonymous]
        [EnableRateLimiting("login")] // same bucket as the portal login: one budget per client IP
        [ProducesResponseType(typeof(LoginResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(MfaChallengeResponseData), StatusCodes.Status202Accepted)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public Task<IActionResult> AppLogin([FromBody] LoginRequestData request, CancellationToken cancellationToken) =>
            LoginCommon(request, UserSessionSource.Login_App, useCookie: false, autoLoginMode:false, cancellationToken);
        // No cookie here: the app keeps the key in its own secure storage and gets it in the body.
        [HttpPost("/api/auth/app_auto_login")]
        [AllowAnonymous]
        [EnableRateLimiting("login")] // same bucket as the portal login: one budget per client IP
        [ProducesResponseType(typeof(LoginResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(MfaChallengeResponseData), StatusCodes.Status202Accepted)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public Task<IActionResult> AppAutoLogin([FromBody] LoginRequestData request, CancellationToken cancellationToken) =>
            LoginCommon(request, UserSessionSource.Login_App, useCookie: false, autoLoginMode: true, cancellationToken);
        private async Task<IActionResult> LoginCommon(LoginRequestData request, short userSessionSourceId, bool useCookie, bool autoLoginMode, CancellationToken cancellationToken)
        {
            // The portal's trusted-device token is a cookie; the app sends it in the body.
            var trustedDeviceToken = useCookie ? MfaHttp.ReadTrustedDeviceCookie(Request) : request.TrustedDeviceToken;
            var (status, result, mfa) = await authService.LoginAsync(
                request.UserName.Trim(), request.Password.Trim(), request.RememberMe ?? false, userSessionSourceId, request.GpsDeviceSerial, request.ClientSideInfo,
                HttpContext.Connection.RemoteIpAddress?.ToString(), autoLoginMode, cancellationToken, request.PkceChallenge, trustedDeviceToken);
            if (status == LoginStatus.TooManyAttempts)
            {
                // Same answer for every name typed, real or not, so this does not reveal accounts.
                //Response.Headers.RetryAfter = ((int)Math.Ceiling(result.RetryAfter!.Value.TotalSeconds)).ToString();
                return Fail(StatusCodes.Status429TooManyRequests, "TooManyLoginAttempts", "Too many failed login attempts. Try again later.");
            }
            if (status == LoginStatus.GpsDeviceFromAnotherUser)
            {
                // Only returned after the password was verified, so this does not reveal which accounts exist.
                // The code keeps its original value: mobile builds already in use may know it.
                return Fail(StatusCodes.Status409Conflict, "gps_device_belongs_to_another_user", "This device is registered to another user.");
            }
            if (status == LoginStatus.MfaRequired && mfa?.Start is { } challenge)
            {
                // Password right, a code is needed: no tokens and no cookies, only what the client needs to ask for the code.
                return Accepted(new MfaChallengeResponseData
                {
                    ChallengeId = challenge.ChallengeId!,
                    MaskedEmail = challenge.MaskedEmail,
                    ExpiresInSeconds = challenge.ExpiresInSeconds,
                    ResendAvailableInSeconds = challenge.ResendAvailableInSeconds,
                    RememberDeviceDays = challenge.RememberDeviceDays,
                });
            }
            if (status == LoginStatus.MfaChallengeInvalid)
            {
                // After the password was verified, so this does not reveal which accounts exist. Old app builds, which cannot send it, get this too.
                return Fail(StatusCodes.Status400BadRequest, "mfa_pkce_required", "A valid PkceChallenge is required to sign in.");
            }
            if (status == LoginStatus.MfaSendLimited)
            {
                return Fail(StatusCodes.Status429TooManyRequests, "mfa_send_limited", "Too many codes were sent. Try again later.")
                    .WithExtension("RetryAfterSeconds", MfaHttp.Seconds(mfa?.Start?.RetryAfter));
            }
            if (mfa?.Start?.Status == MfaStartStatus.NoAddress)
            {
                // After the password was verified, so this does not reveal which accounts exist. Not a 5xx: trying again never helps.
                return Fail(StatusCodes.Status409Conflict, "mfa_no_email_address", "Your account has no email address for the sign-in code. Ask your company to add one.");
            }
            if (status == LoginStatus.MfaSendFailed)
            {
                return Fail(StatusCodes.Status503ServiceUnavailable, "mfa_send_failed", "The verification code could not be sent. Try again later.");
            }
            if ( status == LoginStatus.Success && result != null)
            {
                if (useCookie)
                {
                    SetRefreshCookie(result);
                    // A trusted device was used: its token was replaced, the browser keeps the new one.
                    if (mfa?.TrustedDeviceToken is { } rotated)
                    {
                        MfaHttp.SetTrustedDeviceCookie(Response, Request, tokenService, mfaOptions.Value, rotated);
                    }
                    return Ok(new LoginResponseData
                    {
                        AccessToken = result.AccessToken,
                        UserSessionInfo = new UserSessionInfoDto
                        {
                            UserId = result.UserId
                        }
                    });
                }
                else 
                return Ok(new MfaLoginResponseData
                {
                    TrustedDeviceToken = mfa?.TrustedDeviceToken,
                    SessionKey = result.SessionKey,
                    RotationCounter = result.RotationCounter,
                    SessionSign = result.SessionSign,
                    AccessToken = result.AccessToken,
                    UserSessionInfo = new UserSessionInfoDto
                    {
                        UserId = result.UserId,
                        CompanyId = result.CompanyId
                    }
                });

            }
            else return Fail(StatusCodes.Status401Unauthorized, "InvalidCredentials", "Invalid username or password.");
        }

        [HttpPost("/api/auth_cookie/check-session")]
        [AllowAnonymous]
        [EnableRateLimiting("refresh")] // unauthenticated + writes to the DB every call
        [ProducesResponseType(typeof(CheckSessionResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> CheckSessionCookie([FromBody] CheckSessionRequestData requestData, CancellationToken cancellationToken)
        {
            var result = await authService.RefreshCookieTokenAsync(ReadCookieKey(), requestData.ClientSideInfo, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
            if ( result != null )
            {
                SetRefreshCookie(result);
                return Ok(new CheckSessionResponseData
                {
                    AccessToken = result.AccessToken,
                    UserSessionInfo = new UserSessionInfoDto
                    {
                        UserId = result.UserId
                    }
                });
            }
            else
            {
                ClearRefreshCookie();
                return Unauthorized();
            }

        }
        [HttpPost("/api/auth/check-session")]
        [AllowAnonymous]
        [EnableRateLimiting("refresh")] // unauthenticated + writes to the DB every call
        [ProducesResponseType(typeof(CheckSessionResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> CheckSession([FromBody] CheckSessionRequestData requestData, CancellationToken cancellationToken)
        {
            var result = await authService.RefreshTokenAsync(requestData.SessionKey??"", requestData.RotationCounter??0, requestData.SessionSign??"", false, requestData.ClientSideInfo, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
            if (result != null)
            {
                return Ok(new CheckSessionResponseData
                {
                    AccessToken = result.AccessToken,
                    RotationCounter = result.RotationCounter,
                    SessionSign = result.SessionSign,
                    UserSessionInfo = new UserSessionInfoDto
                    {
                        UserId = result.UserId,
                        CompanyId = result.CompanyId
                    }
                });
            }
            else
            {
                return Unauthorized();
            }

        }
        [HttpPost("/api/auth/check-app-session")]
        [AllowAnonymous]
        [EnableRateLimiting("refresh")] // unauthenticated + writes to the DB every call
        [ProducesResponseType(typeof(CheckSessionResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> CheckAppSession([FromBody] CheckSessionRequestData requestData, CancellationToken cancellationToken)
        {
            var result = await authService.RefreshTokenAsync(requestData.SessionKey ?? "", requestData.RotationCounter ?? 0, requestData.SessionSign ?? "", true, requestData.ClientSideInfo, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
            if (result != null)
            {
                return Ok(new CheckSessionResponseData
                {
                    AccessToken = result.AccessToken,
                    RotationCounter = result.RotationCounter,
                    SessionSign = result.SessionSign,
                    UserSessionInfo = new UserSessionInfoDto
                    {
                        UserId = result.UserId,
                        CompanyId = result.CompanyId
                    },
                    AppLocationTokenInfo = result.AppLocationTokenInfo
                });
            }
            else
            {
                return Unauthorized();
            }

        }
        [HttpPost("/api/auth/refresh-app-location-token")]
        [AllowAnonymous]
        [EnableRateLimiting("location-refresh")] // own bucket: background refreshes must not use up the app's "refresh" budget
        [ProducesResponseType(typeof(RefreshAppLocationTokenResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        // Nullable on purpose: a missing refresh_token is just an invalid key (401 like every other refused key),
        // not a validation error ([ApiController] would answer a non-nullable one with a 400).
        public async Task<IActionResult> RefreshAppLocationToken([FromForm] string? refresh_token, CancellationToken cancellationToken)
        {
            var result = await authService.RefreshAppLocationTokenAsync(refresh_token, HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
            if (result != null)
            {
                return Ok(result);
            }
            else
            {
                return Unauthorized();
            }

        }
        [HttpPost("/api/auth_cookie/refresh")]
        [AllowAnonymous]
        [EnableRateLimiting("refresh")] // unauthenticated + writes to the DB every call
        [ProducesResponseType(typeof(RefreshKeyResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> RefreshSessionCookie( CancellationToken cancellationToken)
        {
            var result = await authService.RefreshCookieTokenAsync(ReadCookieKey(), null, null, cancellationToken);
            if (result != null)
            {
                SetRefreshCookie(result);
                return Ok(new RefreshKeyResponseData
                {
                    AccessToken = result.AccessToken,
                    //RotationCounter = result.RotationCounter,
                    //SessionSign = result.SessionSign
                });
            }
            else
            {
                ClearRefreshCookie();
                return Unauthorized();
            }
        }
        [HttpPost("/api/auth/refresh")]
        [AllowAnonymous]
        [EnableRateLimiting("refresh")] // unauthenticated + writes to the DB every call
        [ProducesResponseType(typeof(RefreshKeyResponseData), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> RefreshSession([FromBody] RefreshKeyRequestData requestData, CancellationToken cancellationToken)
        {
            var result = await authService.RefreshTokenAsync(requestData.SessionKey, requestData.RotationCounter, requestData.SessionSign, false, null, null, cancellationToken);
            if (result != null)
            {
                return Ok(new RefreshKeyResponseData
                {
                    AccessToken = result.AccessToken,
                    RotationCounter = result.RotationCounter,
                    SessionSign = result.SessionSign
                });
            }
            else
            {
                return Unauthorized();
            }
        }
        [HttpPost("/api/auth_cookie/logout")]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> Logout(CancellationToken cancellationToken)
        {
            await authService.LogoutCookieAsync(ReadCookieKey(), cancellationToken);
            ClearRefreshCookie();
            return Ok();
        }
        [HttpPost("/api/auth/logout")]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> Logout([FromBody] LogOutRequestData requestData, CancellationToken cancellationToken)
        {
            await authService.LogoutAsync(requestData.SessionKey, cancellationToken);
            ClearRefreshCookie();
            return Ok();
        }

        // Creates a JustCreated user and delivers a password reset key; the account becomes
        // Active when the user sets their password through /api/auth/reset-password.
        // /api/auth/register is kept as an alias of the portal registration for existing clients.
        [HttpPost("/api/user/portal_register")]
        [HttpPost("/api/user/register")]
        [AllowAnonymous]
        [EnableRateLimiting("register")] // own bucket: must not eat into the login budget on a shared IP
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status409Conflict)]
        public Task<IActionResult> PortalRegister([FromBody] RegisterUserData request, CancellationToken cancellationToken) =>
            RegisterCommon(request, UserSource.Registration_Portal, cancellationToken);

        [HttpPost("/api/user/app_register")]
        [AllowAnonymous]
        [EnableRateLimiting("register")] // same bucket as the portal registration: one budget per client IP
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status409Conflict)]
        public Task<IActionResult> AppRegister([FromBody] RegisterUserData request, CancellationToken cancellationToken) =>
            RegisterCommon(request, UserSource.Registration_App, cancellationToken);

        private async Task<IActionResult> RegisterCommon(RegisterUserData request, short userSourceId, CancellationToken cancellationToken)
        {
            var result = await authService.RegisterUserAsync(request, userSourceId, request.ClientSideInfo,
                HttpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
            if (result.Status == RegisterUserStatus.Success)
            {
                return NoContent();
            }

            foreach (var (field, messages) in result.Errors!)
            {
                foreach (var message in messages)
                {
                    ModelState.AddModelError(field, message);
                }
            }
            return result.Status == RegisterUserStatus.Conflict
                ? ValidationProblem(modelStateDictionary: ModelState, statusCode: StatusCodes.Status409Conflict)
                : ValidationProblem(ModelState);
        }

        // Always 204, whether or not a matching user exists — the response must not reveal
        // which accounts are registered. The key is delivered out-of-band, never returned.
        [HttpPost("/api/auth/request-password-reset")]
        [AllowAnonymous]
        [EnableRateLimiting("password-reset-request")] // triggers outbound e-mail; per-account cooldown is in AuthService
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> RequestPasswordReset([FromBody] RequestPasswordResetData request, CancellationToken cancellationToken)
        {
            await authService.RequestPasswordResetAsync(request.Identifier.Trim(), cancellationToken);
            return NoContent();
        }

        [HttpPost("/api/auth/reset-password")]
        [AllowAnonymous]
        [EnableRateLimiting("password-reset")] // guessing guard for reset keys
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordData request, CancellationToken cancellationToken)
        {
            var result = await authService.ResetPasswordAsync(request.ResetKey, request.NewPassword, cancellationToken);

            switch (result.Status)
            {
                case ResetPasswordStatus.Success:
                    return NoContent();
                case ResetPasswordStatus.PasswordRejected:
                    foreach (var error in result.PasswordErrors!)
                    {
                        ModelState.AddModelError(nameof(request.NewPassword), error);
                    }
                    return ValidationProblem(ModelState);
                case ResetPasswordStatus.IdentifierTaken:
                    return Fail(StatusCodes.Status409Conflict, "IdentifierTaken", "This e-mail address or user name is already used by another account.");
                default:
                    return Fail(StatusCodes.Status400BadRequest, "ResetKeyInvalid", "The password reset key is invalid or has expired.");
            }
        }




        private string ReadCookieKey() =>
            Request.Cookies.TryGetValue(tokenService.RefreshCookieName, out var key) ? key : "";

        private void SetRefreshCookie(SessionCheckResult result) =>
            Response.Cookies.Append(tokenService.RefreshCookieName, result.CompositeCookieKey!,
                tokenService.BuildRefreshCookieOptions(Request.IsHttps, result.CookieExpiresUtc));

        private void ClearRefreshCookie() =>
            Response.Cookies.Delete(tokenService.RefreshCookieName,
                tokenService.BuildRefreshCookieOptions(Request.IsHttps, null)); // same attributes as when it was set
    }
}
