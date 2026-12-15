using db_model.Mfa;
using mf.aiApi.mainDatabase.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.Mfa
{
    /// <summary>How many rows one cleanup run deleted.</summary>
    public sealed record MfaCleanupResult(int Challenges, int TrustedDevices, int Events);

    /// <summary>
    /// Deletes old MFA rows (spec 2.6), once at startup and then daily; modelled on <c>ClientLogRetentionService</c>: the singleton creates a
    /// scope per run. A challenge is worthless a day after it was made (its code lives minutes). A trusted device is kept for 30 days after it
    /// expired or was revoked, so the list and the audit trail can still be explained; its session links go with it (cascade). Events are kept
    /// for <c>Mfa:EventRetentionDays</c>, far longer than the 24 hours the limits look back.
    /// </summary>
    public sealed class MfaCleanupService(IServiceScopeFactory scopeFactory, IOptions<MfaOptions> options, TimeProvider time, ILogger<MfaCleanupService> logger) : BackgroundService
    {
        private static readonly TimeSpan RunInterval = TimeSpan.FromHours(24);
        public static readonly TimeSpan ChallengeRetention = TimeSpan.FromDays(1);
        public static readonly TimeSpan DeviceGracePeriod = TimeSpan.FromDays(30);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<MainDatabaseContext>();
                    var result = await RunOnceAsync(db, options.Value, time.GetUtcNow().UtcDateTime, stoppingToken);
                    if (result.Challenges + result.TrustedDevices + result.Events > 0)
                    {
                        logger.LogInformation("MFA cleanup: deleted {Challenges} challenges, {Devices} trusted devices, {Events} events",
                            result.Challenges, result.TrustedDevices, result.Events);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    // Housekeeping: a failed run logs and retries next cycle, it never takes the host down.
                    logger.LogError(ex, "MFA cleanup run failed");
                }

                await Task.Delay(RunInterval, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
            }
        }

        /// <summary>One cleanup pass at <paramref name="now"/> (public so a test can run it without waiting a day).</summary>
        public static async Task<MfaCleanupResult> RunOnceAsync(DbContext db, MfaOptions options, DateTime now, CancellationToken cancellationToken)
        {
            var challengeCutoff = now - ChallengeRetention;
            var deviceCutoff = now - DeviceGracePeriod;
            var eventCutoff = now - options.EventRetention;

            var challenges = await db.Set<MfaChallenge>()
                .Where(c => c.CreationDate < challengeCutoff)
                .ExecuteDeleteAsync(cancellationToken);
            var devices = await db.Set<MfaTrustedDevice>()
                .Where(d => d.ExpirationDate < deviceCutoff || (d.RevokedDate != null && d.RevokedDate < deviceCutoff))
                .ExecuteDeleteAsync(cancellationToken);
            var events = await db.Set<MfaEvent>()
                .Where(e => e.CreationDate < eventCutoff)
                .ExecuteDeleteAsync(cancellationToken);
            return new MfaCleanupResult(challenges, devices, events);
        }
    }
}
