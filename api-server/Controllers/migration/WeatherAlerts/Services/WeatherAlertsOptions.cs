namespace api_server.WeatherAlerts
{
    /// <summary>Bound from the "WeatherAlerts" configuration section.</summary>
    public class WeatherAlertsOptions
    {
        /// <summary>
        /// The secret in the OpenWeather push URL (<c>/api/weather-alerts/openweather/{token}</c>). Empty means the endpoint is off and answers
        /// 404 like any unknown address. Keep it in local configuration, never in git, and never in a log: it is part of a URL.
        /// </summary>
        public string? OpenWeatherInboxToken { get; set; }
    }
}
