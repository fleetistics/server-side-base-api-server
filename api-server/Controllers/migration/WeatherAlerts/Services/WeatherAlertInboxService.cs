using System.Security.Cryptography;
using System.Text;
using db_model.WeatherAlerts;
using exs.Database.Commons.Interfaces;
using Microsoft.Extensions.Options;

namespace api_server.WeatherAlerts
{
    public interface IWeatherAlertInboxService
    {
        /// <summary>False when the secret is not configured or <paramref name="token"/> is not it. Compares in constant time.</summary>
        bool IsTokenValid(string? token);

        /// <summary>Stores the body unchanged for the feeder, which parses it. Nothing is read or checked here, so the answer is immediate.</summary>
        Task StoreAsync(string body, short sourceId, CancellationToken cancellationToken);
    }

    /// <summary>The OpenWeather push inbox: the API only takes the body in; the weather alerts feeder does everything else.</summary>
    public sealed class WeatherAlertInboxService(IRepository repository, IOptions<WeatherAlertsOptions> options) : IWeatherAlertInboxService
    {
        public bool IsTokenValid(string? token)
        {
            var secret = options.Value.OpenWeatherInboxToken;
            if (string.IsNullOrEmpty(secret) || token == null) return false;
            // Hashes first: FixedTimeEquals needs equal lengths, and this way the length of the secret does not leak either.
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(secret)), SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        }

        public async Task StoreAsync(string body, short sourceId, CancellationToken cancellationToken)
        {
            repository.Create(new WeatherAlertInbox { Body = body, SourceId = sourceId });
            await repository.SaveAsync(cancellationToken);
        }
    }
}
