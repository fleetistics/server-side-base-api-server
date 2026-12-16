using db_model.Mfa;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.Mfa
{
    /// <summary>
    /// The audit trail (<c>mfa_event</c>) and the per-user limits counted from it (spec 3, 4.2-4.4). <see cref="Add"/> only puts the row into
    /// the repository: the caller saves it together with the change it belongs to.
    /// </summary>
    public sealed class MfaEventLog(IRepository repository, IOptions<MfaOptions> options, TimeProvider time)
    {
        private readonly MfaOptions _options = options.Value;

        /// <param name="challengeIdHash">The hash, never the plain id.</param>
        public void Add(int? userId, short typeId, byte[]? challengeIdHash = null, string? ip = null) =>
            repository.Create(new MfaEvent
            {
                UserId = userId,
                TypeId = typeId,
                ChallengeIdHash = challengeIdHash,
                Ip = ip is { Length: > 64 } ? ip[..64] : ip,
                CreationDate = time.GetUtcNow().UtcDateTime,
            });

        /// <summary>Null while the user may still get a code email; otherwise how long until they may (hourly send limit).</summary>
        public async Task<TimeSpan?> SendRetryAfterAsync(int userId, CancellationToken cancellationToken)
        {
            var now = time.GetUtcNow().UtcDateTime;
            var times = await TimesAsync(userId, MfaEventType.CodeSent, MfaOptions.HourWindow, now, cancellationToken);
            return MfaRules.RetryAfter(times, now, MfaOptions.HourWindow, _options.SendsPerHourLimit);
        }

        /// <summary>Null while the user may still try a code; otherwise how long until they may (the hourly and the daily failure limit, whichever lasts longer).</summary>
        public async Task<TimeSpan?> FailureRetryAfterAsync(int userId, CancellationToken cancellationToken)
        {
            var now = time.GetUtcNow().UtcDateTime;
            // One query for the longer window; the hourly count is taken from the same rows.
            var day = await TimesAsync(userId, MfaEventType.CodeFailed, MfaOptions.DayWindow, now, cancellationToken);
            var hourly = MfaRules.RetryAfter(day, now, MfaOptions.HourWindow, _options.FailuresPerHourLimit);
            var daily = MfaRules.RetryAfter(day, now, MfaOptions.DayWindow, _options.FailuresPerDayLimit);
            return hourly is null ? daily : daily is null ? hourly : hourly > daily ? hourly : daily;
        }

        private async Task<List<DateTime>> TimesAsync(int userId, short typeId, TimeSpan window, DateTime now, CancellationToken cancellationToken)
        {
            var from = now - window;
            // Rows added in this request but not saved yet are not counted: the caller saves them right after, and each request counts what was saved before it.
            return await repository
                .GetQueryable<MfaEvent>(e => e.UserId == userId && e.TypeId == typeId && e.CreationDate > from)
                .AsNoTracking()
                .Select(e => e.CreationDate)
                .ToListAsync(cancellationToken);
        }
    }
}
