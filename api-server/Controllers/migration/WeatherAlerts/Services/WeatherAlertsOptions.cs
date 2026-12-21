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

        /// <summary>GET /api/weather-alerts/status says the feeder is stale when its lifecycle job has not finished a run without error for this long (the job runs every 60 s).</summary>
        public int FeederStaleSeconds { get; set; } = 180;

        /// <summary>... and when the newest OpenWeather push in the inbox is older than this many minutes (or there is none).</summary>
        public int OpenWeatherStaleMinutes { get; set; } = 30;
    }
}
