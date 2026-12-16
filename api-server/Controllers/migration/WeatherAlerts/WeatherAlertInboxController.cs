using System.Text;
using api_server.Controllers.Base;
using db_model.WeatherAlerts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace api_server.WeatherAlerts
{
    /// <summary>
    /// Where OpenWeather pushes its alerts (through the old system's relay first, directly later: only the URL at OpenWeather changes).
    /// Anonymous, the secret is in the address. Takes the raw body in and answers; the weather alerts feeder reads the inbox table.
    /// </summary>
    public class WeatherAlertInboxController(IWeatherAlertInboxService inbox) : BaseAPIController
    {
        /// <summary>The largest body kept. One alert is a few KB; this is generous.</summary>
        public const int MaxBodyBytes = 256 * 1024;

        /// <summary>Set by the relay (any value) so the inbox can tell it from a direct push.</summary>
        public const string SourceHeader = "X-Weather-Alerts-Source";

        /// <summary>
        /// 200 when stored. 404 when the token is wrong or the endpoint is not configured (it does not say which, so the address cannot be probed).
        /// 400 for an empty body, 413 above <see cref="MaxBodyBytes"/>.
        /// </summary>
        [HttpPost("/api/weather-alerts/openweather/{token}")]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
        public async Task<IActionResult> OpenWeatherPush([FromRoute] string? token, CancellationToken cancellationToken)
        {
            if (!inbox.IsTokenValid(token))
            {
                return Fail(StatusCodes.Status404NotFound, "NotFound", "Not found.");
            }
            if (Request.ContentLength > MaxBodyBytes)
            {
                return Fail(StatusCodes.Status413PayloadTooLarge, "BodyTooLarge", "The body is too large.");
            }

            // Read at most one byte more than the limit: a chunked body has no Content-Length to check.
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxBodyBytes)
                {
                    return Fail(StatusCodes.Status413PayloadTooLarge, "BodyTooLarge", "The body is too large.");
                }
            }
            if (buffer.Length == 0)
            {
                return Fail(StatusCodes.Status400BadRequest, "EmptyBody", "The body is empty.");
            }

            // Unchanged: decoded as UTF-8 (what OpenWeather sends) and stored as it came, without a parse or a trim.
            var body = new UTF8Encoding(false).GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
            var source = Request.Headers.ContainsKey(SourceHeader) ? WeatherAlertInboxSource.Relay : WeatherAlertInboxSource.Direct;
            await inbox.StoreAsync(body, source, cancellationToken);
            return Ok();
        }
    }
}
