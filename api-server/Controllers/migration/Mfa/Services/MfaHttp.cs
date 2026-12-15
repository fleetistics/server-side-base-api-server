using api_server.Auth;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Mfa
{
    /// <summary>Small HTTP helpers shared by the login endpoints and the MFA endpoints: the trusted-device cookie and extra fields on error answers.</summary>
    public static class MfaHttp
    {
        /// <summary>The trusted-device cookie of the portal. HttpOnly, with the refresh cookie's Secure, SameSite and path (/api/auth_cookie), so the browser sends it only to the cookie endpoints.</summary>
        public const string TrustedDeviceCookieName = "mf_td";

        public static string? ReadTrustedDeviceCookie(HttpRequest request) =>
            request.Cookies.TryGetValue(TrustedDeviceCookieName, out var value) ? value : null;

        /// <summary>Sets the cookie for the device's lifetime; the server decides whether a token is still good, the cookie's expiry is only a ceiling.</summary>
        public static void SetTrustedDeviceCookie(HttpResponse response, HttpRequest request, TokenService tokenService, MfaOptions options, string token) =>
            response.Cookies.Append(TrustedDeviceCookieName, token,
                tokenService.BuildRefreshCookieOptions(request.IsHttps, DateTime.UtcNow + options.TrustedDeviceLifetime));

        /// <summary>Adds a field next to <c>code</c> in a ProblemDetails answer made by <c>Fail</c> (spec 6).</summary>
        public static ObjectResult WithExtension(this ObjectResult result, string key, object value)
        {
            ((ProblemDetails)result.Value!).Extensions[key] = value;
            return result;
        }

        public static int Seconds(TimeSpan? span) => span is { } s ? (int)Math.Ceiling(s.TotalSeconds) : 0;
    }
}
