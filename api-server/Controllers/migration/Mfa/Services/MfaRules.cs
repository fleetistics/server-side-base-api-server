using db_model.Mfa;

namespace api_server.Mfa
{
    /// <summary>What a challenge allows right now (<see cref="MfaRules.Evaluate"/>).</summary>
    public enum MfaChallengeState
    {
        /// <summary>A verify attempt may be counted and the code compared.</summary>
        Open,
        /// <summary>A code was already accepted.</summary>
        Consumed,
        /// <summary>Replaced by a newer challenge, or locked out.</summary>
        Invalidated,
        /// <summary>The code lifetime is over.</summary>
        Expired,
        /// <summary>All attempts are used: the challenge must be invalidated and the error is the uniform one.</summary>
        OutOfAttempts,
    }

    /// <summary>The decisions of the MFA flow that depend only on values and the clock (spec 4.3, 4.4, 3). Pure.</summary>
    public static class MfaRules
    {
        /// <summary>
        /// The state of a challenge at <paramref name="now"/> (UTC). A final state (consumed, invalidated) wins over expiry, and expiry over
        /// attempts, so the same row always gets the same answer whichever way it ended.
        /// </summary>
        public static MfaChallengeState Evaluate(MfaChallenge challenge, DateTime now, MfaOptions options)
        {
            if (challenge.ConsumedDate is not null) return MfaChallengeState.Consumed;
            if (challenge.InvalidatedDate is not null) return MfaChallengeState.Invalidated;
            if (challenge.ExpirationDate <= now) return MfaChallengeState.Expired;
            if (challenge.Attempts >= options.MaxAttemptsPerChallenge) return MfaChallengeState.OutOfAttempts;
            return MfaChallengeState.Open;
        }

        /// <summary>Whole seconds (rounded up) until a resend is allowed again; 0 when it is allowed now.</summary>
        public static int ResendAvailableInSeconds(MfaChallenge challenge, DateTime now, MfaOptions options)
        {
            var remaining = challenge.LastSentDate + options.ResendCooldown - now;
            return remaining <= TimeSpan.Zero ? 0 : (int)Math.Ceiling(remaining.TotalSeconds);
        }

        /// <summary>Whole seconds (rounded up) the current code stays valid; 0 when it has expired.</summary>
        public static int ExpiresInSeconds(MfaChallenge challenge, DateTime now)
        {
            var remaining = challenge.ExpirationDate - now;
            return remaining <= TimeSpan.Zero ? 0 : (int)Math.Ceiling(remaining.TotalSeconds);
        }

        /// <summary>
        /// A rolling-window limit: null while the events inside the window (times in UTC, any order) are fewer than
        /// <paramref name="limit"/>; otherwise how long until the count drops below it again. That is the time until the
        /// (count - limit + 1)th oldest event leaves the window, so over the limit it waits for more than the oldest one.
        /// </summary>
        public static TimeSpan? RetryAfter(IEnumerable<DateTime> eventTimes, DateTime now, TimeSpan window, int limit)
        {
            var inWindow = eventTimes.Where(t => t > now - window).OrderBy(t => t).ToList();
            if (inWindow.Count < limit)
            {
                return null;
            }
            var wait = inWindow[inWindow.Count - limit] + window - now;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }
    }
}
