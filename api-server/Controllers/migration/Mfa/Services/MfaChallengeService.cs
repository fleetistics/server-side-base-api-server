using System.Text.Json;
using api_server.Auth;
using api_server.core;
using api_server.Security;
using db_model.Mfa;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.Mfa
{
    /// <summary>
    /// The challenge flows of spec 4: start a login challenge, verify it, resend its code, and the profile flows that enable or disable MFA.
    /// Follows the step order of the spec. Challenge rows are written as tracked entities, so the <c>LatestUpdate</c> concurrency token makes the
    /// loser of two parallel writes fail (spec 4.9); every such failure is answered with the uniform "invalid" result and nothing else.
    /// The only set-based writes are the bulk invalidation of a user's open challenges and the user and session updates of the profile flows.
    /// Nothing here logs a code, a challenge id, a client secret or a device token.
    /// </summary>
    public sealed class MfaChallengeService(
        IRepository repository,
        IOptions<MfaOptions> options,
        IOptions<JwtOptions> jwtOptions,
        MfaEventLog events,
        IMfaCodeSender codeSender,
        TrustedDeviceService devices,
        SecurityPolicyService securityPolicy,
        TimeProvider time,
        ILogger<MfaChallengeService> logger)
    {
        private readonly MfaOptions _options = options.Value;
        private readonly byte[] _key = MfaCrypto.DeriveKey(jwtOptions.Value.SigningKey, options.Value.KeySecret);

        // =========================================================================================
        // Login
        // =========================================================================================

        /// <summary>
        /// Spec 4.2 step 5: a flagged user logged in without a trusted device. Checks the hourly send limit, queues the code email, replaces the
        /// user's open login challenges and saves the new one (with the email and the audit events) in one save.
        /// </summary>
        /// <param name="pkceHash">The 32 bytes behind the client's <c>PkceChallenge</c> (see <see cref="MfaCrypto.ParsePkceChallenge"/>); the caller answers 400 when it was malformed.</param>
        public async Task<MfaStartResult> StartLoginAsync(User user, byte[] pkceHash, MfaPendingLogin pending, string? clientIp, CancellationToken cancellationToken)
        {
            using var activity = Telemetry.Source.StartActivity("auth.mfa.start_login");
            activity?.SetTag("app.user.id", user.Id);
            var started = await IssueAsync(user, MfaChallengeKind.Login, pkceHash, JsonSerializer.Serialize(pending with { CodeSentTo = user.Email?.Trim() }), clientIp, cancellationToken);
            if (started.Status != MfaStartStatus.Started) return started;
            var policy = await securityPolicy.ForUserAsync(user.Id, cancellationToken);
            return started with { RememberDeviceDays = (int)policy.RememberDevice.TotalDays };
        }

        /// <summary>Spec 4.3. Never throws for a bad request: every failure is <see cref="MfaCheckStatus.Invalid"/>.</summary>
        public async Task<MfaVerifyResult> VerifyLoginAsync(string? challengeId, string? code, string? secret, bool rememberDevice, string? clientIp, CancellationToken cancellationToken)
        {
            using var activity = Telemetry.Source.StartActivity("auth.mfa.verify");

            var challenge = await LoadOpenAsync(challengeId, MfaChallengeKind.Login, cancellationToken);
            if (challenge is null)
            {
                return new MfaVerifyResult(MfaCheckStatus.Invalid);
            }
            activity?.SetTag("app.user.id", challenge.UserId);

            // Re-checked here: up to the code lifetime has passed since the password was.
            if (await FindLoginUserAsync(challenge, cancellationToken) is null)
            {
                return new MfaVerifyResult(MfaCheckStatus.Invalid);
            }

            var (status, retryAfter) = await CheckAndConsumeAsync(challenge, code, secret, requirePkce: true, clientIp, cancellationToken);
            if (status != MfaCheckStatus.Ok)
            {
                return new MfaVerifyResult(status, retryAfter);
            }

            var pending = ReadPending(challenge.PendingLogin);
            if (pending is null)
            {
                // Cannot happen for a challenge made by StartLoginAsync; refused rather than guessed at.
                logger.LogError("MFA login challenge of user {UserId} has no readable pending login", challenge.UserId);
                return new MfaVerifyResult(MfaCheckStatus.Invalid);
            }

            await InvalidateOpenAsync(challenge.UserId, MfaChallengeKind.Login, except: challenge.ChallengeIdHash, cancellationToken);
            if (pending.CodeSentTo is { } sentTo)
            {
                await MarkEmailVerifiedAsync(challenge.UserId, sentTo, cancellationToken);
            }

            MfaIssuedDevice? device = null;
            if (rememberDevice)
            {
                device = await devices.CreateAsync(challenge.UserId, pending.UserSessionSourceId, pending.ClientSideInfo, clientIp, cancellationToken);
            }
            logger.LogInformation("MFA code accepted for user {UserId}", challenge.UserId);
            return new MfaVerifyResult(MfaCheckStatus.Ok, null, challenge.UserId, pending, device);
        }

        /// <summary>Spec 4.4: a new code for an open login challenge. The client secret is required, as for verify.</summary>
        public async Task<MfaResendResult> ResendAsync(string? challengeId, string? secret, string? clientIp, CancellationToken cancellationToken)
        {
            using var activity = Telemetry.Source.StartActivity("auth.mfa.resend");

            var challenge = await LoadOpenAsync(challengeId, MfaChallengeKind.Login, cancellationToken);
            // A challenge with no attempts left cannot be resent: a resend does not give attempts back, so the new code could never be tried.
            if (challenge is null || MfaRules.Evaluate(challenge, Now(), _options) != MfaChallengeState.Open)
            {
                return new MfaResendResult(MfaResendStatus.Invalid);
            }
            activity?.SetTag("app.user.id", challenge.UserId);

            // A wrong secret is a failed attempt like a wrong code (it counts against the same budget).
            if (challenge.PkceHash is null || !MfaCrypto.PkceMatches(challenge.PkceHash, secret))
            {
                events.Add(challenge.UserId, MfaEventType.CodeFailed, challenge.ChallengeIdHash, clientIp);
                await repository.SaveAsync(cancellationToken);
                return new MfaResendResult(MfaResendStatus.Invalid);
            }

            var user = await FindLoginUserAsync(challenge, cancellationToken);
            if (user is null)
            {
                return new MfaResendResult(MfaResendStatus.Invalid);
            }

            var now = Now();
            var wait = MfaRules.ResendAvailableInSeconds(challenge, now, _options);
            if (wait > 0)
            {
                return new MfaResendResult(MfaResendStatus.Cooldown, ResendAvailableInSeconds: wait);
            }
            var limited = await events.SendRetryAfterAsync(challenge.UserId, cancellationToken);
            if (limited is not null)
            {
                return new MfaResendResult(MfaResendStatus.SendLimited, RetryAfter: limited);
            }

            // Queued first: when it fails nothing has changed, and the old code still works.
            var code = MfaCrypto.GenerateCode(_options.CodeLengthDigits);
            var queued = await codeSender.QueueAsync(user, code, _options.CodeLifetime, cancellationToken);
            if (queued != MfaSendResult.Queued)
            {
                return await FailedSendAsync<MfaResendResult>(challenge.UserId, challenge.ChallengeIdHash, clientIp, queued,
                    noAddress: new MfaResendResult(MfaResendStatus.NoAddress), failed: new MfaResendResult(MfaResendStatus.SendFailed), cancellationToken);
            }

            challenge.CodeHash = MfaCrypto.ComputeCodeHash(_key, challenge.ChallengeIdHash, code);
            // The new code went to the address of now.
            if (ReadPending(challenge.PendingLogin) is { } waiting)
            {
                challenge.PendingLogin = JsonSerializer.Serialize(waiting with { CodeSentTo = user.Email?.Trim() });
            }
            challenge.ResendCount++;
            challenge.LastSentDate = now;
            challenge.ExpirationDate = now + _options.CodeLifetime;
            // Attempts is deliberately not reset: the challenge keeps its attempts in total, so a resend does not widen the guessing budget.
            events.Add(challenge.UserId, MfaEventType.CodeSent, challenge.ChallengeIdHash, clientIp);
            events.Add(challenge.UserId, MfaEventType.Resent, challenge.ChallengeIdHash, clientIp);
            try
            {
                await repository.SaveAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // A parallel verify or resend changed the challenge first. Neither the email nor the new code was saved.
                Abandon(challenge);
                return new MfaResendResult(MfaResendStatus.Cooldown, ResendAvailableInSeconds: (int)Math.Ceiling(_options.ResendCooldown.TotalSeconds));
            }
            return new MfaResendResult(MfaResendStatus.Sent, MfaRules.ExpiresInSeconds(challenge, now), (int)Math.Ceiling(_options.ResendCooldown.TotalSeconds));
        }

        // =========================================================================================
        // Profile: enable and disable (caller already authenticated, no client secret)
        // =========================================================================================

        /// <summary>Spec 4.6 <c>start</c>: sends a code to the caller's email to enable (<see cref="MfaChallengeKind.EnableMfa"/>) or disable (<see cref="MfaChallengeKind.DisableMfa"/>) MFA.</summary>
        public async Task<MfaStartResult> StartProfileAsync(int userId, short kind, string? clientIp, CancellationToken cancellationToken)
        {
            using var activity = Telemetry.Source.StartActivity("auth.mfa.start_profile");
            activity?.SetTag("app.user.id", userId);

            var user = await FindEligibleUserAsync(userId, requireMfaOn: false, cancellationToken);
            if (user is null)
            {
                return new MfaStartResult(MfaStartStatus.NotAllowed);
            }
            if (kind == MfaChallengeKind.EnableMfa)
            {
                if (user.IsEmailVerified != true) return new MfaStartResult(MfaStartStatus.EmailNotVerified);
                if (user.IsMfaEnabled == true) return new MfaStartResult(MfaStartStatus.AlreadyInState);
            }
            else if (kind == MfaChallengeKind.DisableMfa)
            {
                if (user.IsMfaEnabled != true) return new MfaStartResult(MfaStartStatus.AlreadyInState);
            }
            else if (kind == MfaChallengeKind.ConfirmEmail)
            {
                if (user.IsEmailVerified == true) return new MfaStartResult(MfaStartStatus.AlreadyInState);
                var address = JsonSerializer.Serialize(new PendingEmail(user.Email?.Trim() ?? ""));
                return await IssueAsync(user, kind, pkceHash: null, pendingLogin: address, clientIp, cancellationToken);
            }
            else
            {
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "A profile challenge is for enabling or disabling MFA, or for confirming the address.");
            }
            return await IssueAsync(user, kind, pkceHash: null, pendingLogin: null, clientIp, cancellationToken);
        }

        /// <summary>
        /// Spec 4.6 <c>confirm</c>: checks the code (same rules as verify, no client secret), then switches MFA on or off, revokes all trusted devices
        /// and, when enabling, ends the user's other sessions (<paramref name="currentSessionId"/> stays).
        /// </summary>
        public async Task<MfaConfirmResult> ConfirmProfileAsync(int userId, short kind, string? challengeId, string? code, int currentSessionId, string? clientIp, CancellationToken cancellationToken)
        {
            using var activity = Telemetry.Source.StartActivity("auth.mfa.confirm_profile");
            activity?.SetTag("app.user.id", userId);

            var challenge = await LoadOpenAsync(challengeId, kind, cancellationToken);
            // Another user's challenge is answered like an unknown one.
            if (challenge is null || challenge.UserId != userId || await FindEligibleUserAsync(userId, requireMfaOn: false, cancellationToken) is null)
            {
                return new MfaConfirmResult(MfaCheckStatus.Invalid);
            }

            var (status, retryAfter) = await CheckAndConsumeAsync(challenge, code, secret: null, requirePkce: false, clientIp, cancellationToken);
            if (status != MfaCheckStatus.Ok)
            {
                return new MfaConfirmResult(status, retryAfter);
            }

            var enable = kind == MfaChallengeKind.EnableMfa;
            // Set-based on purpose: a parallel PATCH of the user (another field) must not make this fail on the user's own concurrency token.
            await repository.GetQueryable<User>(u => u.Id == userId && u.StatusId == UserStatus.Active)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsMfaEnabled, enable), cancellationToken);

            await devices.RevokeAllAsync(userId, clientIp, cancellationToken);
            await InvalidateOpenAsync(userId, kind, except: challenge.ChallengeIdHash, cancellationToken);
            if (enable)
            {
                // Often turned on because of a suspicion: whoever else is logged in has to come back through the second factor.
                await repository.GetQueryable<UserSession>(s => s.UserId == userId && s.StatusId == UserSessionStatus.Active && s.Id != currentSessionId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.StatusId, UserSessionStatus.LoggedOutByUser), cancellationToken);
            }
            events.Add(userId, enable ? MfaEventType.MfaEnabled : MfaEventType.MfaDisabled, challenge.ChallengeIdHash, clientIp);
            await repository.SaveAsync(cancellationToken);
            logger.LogInformation("MFA {State} for user {UserId}", enable ? "enabled" : "disabled", userId);
            return new MfaConfirmResult(MfaCheckStatus.Ok);
        }

        /// <summary>
        /// The code that proves the caller's address is theirs. It marks the address as verified and changes nothing else: not the MFA flag, not the
        /// trusted devices, not the sessions.
        /// </summary>
        public async Task<MfaConfirmResult> ConfirmEmailAsync(int userId, string? challengeId, string? code, string? clientIp, CancellationToken cancellationToken)
        {
            using var activity = Telemetry.Source.StartActivity("auth.mfa.confirm_email");
            activity?.SetTag("app.user.id", userId);

            var challenge = await LoadOpenAsync(challengeId, MfaChallengeKind.ConfirmEmail, cancellationToken);
            if (challenge is null || challenge.UserId != userId || await FindEligibleUserAsync(userId, requireMfaOn: false, cancellationToken) is null)
            {
                return new MfaConfirmResult(MfaCheckStatus.Invalid);
            }
            var (status, retryAfter) = await CheckAndConsumeAsync(challenge, code, secret: null, requirePkce: false, clientIp, cancellationToken);
            if (status != MfaCheckStatus.Ok)
            {
                return new MfaConfirmResult(status, retryAfter);
            }
            await InvalidateOpenAsync(userId, MfaChallengeKind.ConfirmEmail, except: challenge.ChallengeIdHash, cancellationToken);
            var address = ReadEmail(challenge.PendingLogin);
            // Refused like a wrong code when the address was changed after the code was sent.
            var verified = address is not null && await MarkEmailVerifiedAsync(userId, address, cancellationToken);
            return new MfaConfirmResult(verified ? MfaCheckStatus.Ok : MfaCheckStatus.Invalid);
        }

        /// <summary>The caller's MFA state for the profile screen; null when the user does not exist or is not active.</summary>
        public async Task<MfaProfileStatus?> GetProfileAsync(int userId, CancellationToken cancellationToken)
        {
            var user = await FindEligibleUserAsync(userId, requireMfaOn: false, cancellationToken);
            return user is null ? null : new MfaProfileStatus(user.IsMfaEnabled == true, user.IsEmailVerified == true, MfaCrypto.MaskEmail(user.Email?.Trim()));
        }

        // =========================================================================================
        // Shared steps
        // =========================================================================================

        /// <summary>Spec 4.2 step 5 / 4.6 start: limit, queue the email, replace the open challenges of the kind, save the new one.</summary>
        private async Task<MfaStartResult> IssueAsync(User user, short kind, byte[]? pkceHash, string? pendingLogin, string? clientIp, CancellationToken cancellationToken)
        {
            var limited = await events.SendRetryAfterAsync(user.Id, cancellationToken);
            if (limited is not null)
            {
                return new MfaStartResult(MfaStartStatus.SendLimited, RetryAfter: limited);
            }

            var code = MfaCrypto.GenerateCode(_options.CodeLengthDigits);
            var (challengeId, challengeIdHash) = MfaCrypto.NewChallengeId();

            // Queued before anything is changed: when it fails the user's current challenge, if any, is still usable.
            var queued = await codeSender.QueueAsync(user, code, _options.CodeLifetime, cancellationToken);
            if (queued != MfaSendResult.Queued)
            {
                return await FailedSendAsync<MfaStartResult>(user.Id, null, clientIp, queued,
                    noAddress: new MfaStartResult(MfaStartStatus.NoAddress), failed: new MfaStartResult(MfaStartStatus.SendFailed), cancellationToken);
            }

            var now = Now();
            await InvalidateOpenAsync(user.Id, kind, except: null, cancellationToken);

            var challenge = new MfaChallenge
            {
                ChallengeIdHash = challengeIdHash,
                UserId = user.Id,
                KindId = kind,
                MethodId = MfaMethodType.Email,
                CodeHash = MfaCrypto.ComputeCodeHash(_key, challengeIdHash, code),
                PkceHash = pkceHash,
                PendingLogin = pendingLogin,
                ClientIp = clientIp is { Length: > 64 } ? clientIp[..64] : clientIp,
                CreationDate = now,
                LastSentDate = now,
                ExpirationDate = now + _options.CodeLifetime,
            };
            repository.Create(challenge);
            events.Add(user.Id, MfaEventType.ChallengeIssued, challengeIdHash, clientIp);
            events.Add(user.Id, MfaEventType.CodeSent, challengeIdHash, clientIp);
            // One save: the challenge, the queued email and the events exist together or not at all.
            await repository.SaveAsync(cancellationToken);

            return new MfaStartResult(
                MfaStartStatus.Started,
                challengeId,
                MfaCrypto.MaskEmail(user.Email?.Trim()),
                MfaRules.ExpiresInSeconds(challenge, now),
                (int)Math.Ceiling(_options.ResendCooldown.TotalSeconds));
        }

        /// <summary>
        /// Spec 4.3 steps 3 to 6 (also used by confirm): failure budget, then the attempt is counted and SAVED before anything is compared, then the
        /// client secret and the code, then the challenge is consumed. A concurrency conflict on any save means a parallel request changed the
        /// challenge first, and is answered as invalid.
        /// </summary>
        private async Task<(MfaCheckStatus Status, TimeSpan? RetryAfter)> CheckAndConsumeAsync(MfaChallenge challenge, string? code, string? secret, bool requirePkce, string? clientIp, CancellationToken cancellationToken)
        {
            var retryAfter = await events.FailureRetryAfterAsync(challenge.UserId, cancellationToken);
            if (retryAfter is not null)
            {
                return (MfaCheckStatus.RateLimited, retryAfter);
            }

            var now = Now();
            if (MfaRules.Evaluate(challenge, now, _options) == MfaChallengeState.OutOfAttempts)
            {
                challenge.InvalidatedDate = now;
                events.Add(challenge.UserId, MfaEventType.Locked, challenge.ChallengeIdHash, clientIp);
                await TrySaveAsync(challenge, cancellationToken);
                return (MfaCheckStatus.Invalid, null);
            }

            // Counted and saved before any comparison: parallel guesses on one challenge each need their own winning save.
            challenge.Attempts++;
            if (!await TrySaveAsync(challenge, cancellationToken))
            {
                return (MfaCheckStatus.Invalid, null);
            }

            // Both are always computed (no short-circuit), so the time says nothing about which one was wrong.
            var secretOk = !requirePkce || (challenge.PkceHash is not null & MfaCrypto.PkceMatches(challenge.PkceHash ?? new byte[32], secret));
            var codeOk = MfaCrypto.VerifyCode(_key, challenge.ChallengeIdHash, challenge.CodeHash, code, _options.CodeLengthDigits);
            if (!(secretOk & codeOk))
            {
                events.Add(challenge.UserId, MfaEventType.CodeFailed, challenge.ChallengeIdHash, clientIp);
                await repository.SaveAsync(cancellationToken);
                return (MfaCheckStatus.Invalid, null);
            }

            challenge.ConsumedDate = now;
            events.Add(challenge.UserId, MfaEventType.Succeeded, challenge.ChallengeIdHash, clientIp);
            return await TrySaveAsync(challenge, cancellationToken) ? (MfaCheckStatus.Ok, null) : (MfaCheckStatus.Invalid, null);
        }

        /// <summary>The challenge when it exists, is of this kind and can still be tried: open, or out of attempts (which the check turns into a lockout). Tracked.</summary>
        private async Task<MfaChallenge?> LoadOpenAsync(string? challengeId, short kind, CancellationToken cancellationToken)
        {
            var hash = MfaCrypto.HashChallengeId(challengeId);
            if (hash is null)
            {
                return null;
            }
            var challenge = await repository.GetQueryable<MfaChallenge>(c => c.ChallengeIdHash == hash).FirstOrDefaultAsync(cancellationToken);
            if (challenge is null || challenge.KindId != kind)
            {
                return null;
            }
            return MfaRules.Evaluate(challenge, Now(), _options) is MfaChallengeState.Open or MfaChallengeState.OutOfAttempts ? challenge : null;
        }

        /// <summary>The user when they exist and are Active (and, when asked for, have MFA on). Read-only: nothing here changes the user through this copy.</summary>
        private Task<User?> FindEligibleUserAsync(int userId, bool requireMfaOn, CancellationToken cancellationToken) =>
            repository.GetQueryable<User>(u => u.Id == userId && u.StatusId == UserStatus.Active && (!requireMfaOn || u.IsMfaEnabled == true))
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken);

        /// <summary>
        /// Marks the user's open challenges of a kind as replaced, in one statement (spec 4.9). It moves <c>LatestUpdate</c>, so a verify racing
        /// on an old challenge loses its save, which is intended.
        /// </summary>
        private async Task InvalidateOpenAsync(int userId, short kind, byte[]? except, CancellationToken cancellationToken)
        {
            var now = Now();
            var open = repository.GetQueryable<MfaChallenge>(c => c.UserId == userId && c.KindId == kind && c.ConsumedDate == null && c.InvalidatedDate == null);
            if (except is not null)
            {
                open = open.Where(c => c.ChallengeIdHash != except);
            }
            await open.ExecuteUpdateAsync(s => s.SetProperty(c => c.InvalidatedDate, now), cancellationToken);
        }

        /// <summary>Saves; false when a parallel request changed the challenge first (the tracked copy is then dropped).</summary>
        private async Task<bool> TrySaveAsync(MfaChallenge challenge, CancellationToken cancellationToken)
        {
            try
            {
                await repository.SaveAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                Abandon(challenge);
                return false;
            }
        }

        private void Abandon(MfaChallenge challenge) => repository.DbContext.Entry(challenge).State = EntityState.Detached;

        /// <summary>The queue failed: audit it (the only thing saved) and pick the answer. The address and the code are not logged.</summary>
        private async Task<T> FailedSendAsync<T>(int userId, byte[]? challengeIdHash, string? clientIp, MfaSendResult result, T noAddress, T failed, CancellationToken cancellationToken)
        {
            events.Add(userId, MfaEventType.SendFailed, challengeIdHash, clientIp);
            await repository.SaveAsync(cancellationToken);
            return result == MfaSendResult.NoAddress ? noAddress : failed;
        }

        /// <summary>
        /// The user a login challenge may still be finished for: active, and either with their own two-factor on or, for a portal login, required to
        /// use a code by a company right now. The personal flag is never set by a company rule.
        /// </summary>
        private async Task<User?> FindLoginUserAsync(MfaChallenge challenge, CancellationToken cancellationToken)
        {
            var user = await FindEligibleUserAsync(challenge.UserId, requireMfaOn: false, cancellationToken);
            if (user is null || user.IsMfaEnabled == true)
            {
                return user;
            }
            return ReadPending(challenge.PendingLogin)?.UserSessionSourceId == UserSessionSource.Login_Portal
                && (await securityPolicy.ForUserAsync(user.Id, cancellationToken)).CodeRequired ? user : null;
        }

        /// <summary>
        /// Marks the address as verified, only while it is still the one the code was sent to. A row that says so already is not written: that would
        /// make a profile save open elsewhere fail. True when that address is verified now.
        /// </summary>
        private async Task<bool> MarkEmailVerifiedAsync(int userId, string sentTo, CancellationToken cancellationToken)
        {
            if (sentTo.Length == 0)
            {
                return false;
            }
            var same = repository.GetQueryable<User>(u => u.Id == userId && u.Email != null && u.Email.Trim() == sentTo);
            return await same.Where(u => u.IsEmailVerified != true).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsEmailVerified, true), cancellationToken) == 1
                || await same.AnyAsync(u => u.IsEmailVerified == true, cancellationToken);
        }

        /// <summary>What a <see cref="MfaChallengeKind.ConfirmEmail"/> challenge keeps.</summary>
        private sealed record PendingEmail(string Email);

        private static string? ReadEmail(string? json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }
            try
            {
                return JsonSerializer.Deserialize<PendingEmail>(json)?.Email;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static MfaPendingLogin? ReadPending(string? json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }
            try
            {
                return JsonSerializer.Deserialize<MfaPendingLogin>(json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private DateTime Now() => time.GetUtcNow().UtcDateTime;
    }
}
