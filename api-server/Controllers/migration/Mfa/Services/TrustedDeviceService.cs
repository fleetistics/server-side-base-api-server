using api_server.Auth.Dto;
using api_server.Security;
using db_model.Mfa;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.AppStructure;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.Mfa
{
    /// <summary>
    /// Trusted devices (spec 2.3, 4.2 step 4, 4.7): a device the user chose to trust skips the code until its fixed expiry. The token is 256
    /// random bits shown to the client once and rotated on every use; only its hash is stored.
    /// Methods that only add rows or events leave the saving to the caller where it says so.
    /// </summary>
    public sealed class TrustedDeviceService(IRepository repository, IOptions<MfaOptions> options, MfaEventLog events, TimeProvider time, SecurityPolicyService securityPolicy)
    {
        private readonly MfaOptions _options = options.Value;

        /// <summary>
        /// Login with a device token: when it matches an unrevoked, unexpired device of this user for this session source, the token is rotated
        /// (new token, same row) and returned. Null when there is no match, or when another login used the same token first (the user is then
        /// asked for a code, as for an unknown device).
        /// </summary>
        public async Task<MfaDeviceUse?> TryUseAsync(int userId, string? token, short sessionSourceId, CancellationToken cancellationToken)
        {
            var hash = MfaCrypto.HashDeviceToken(token);
            if (hash is null)
            {
                return null;
            }

            var now = time.GetUtcNow().UtcDateTime;
            // A shorter company setting counts for devices trusted earlier too.
            var oldest = now - (await securityPolicy.ForUserAsync(userId, cancellationToken)).RememberDevice;
            var device = await repository
                .GetQueryable<MfaTrustedDevice>(d => d.UserId == userId && d.TokenHash == hash && d.RevokedDate == null
                    && d.ExpirationDate > now && d.CreationDate > oldest && d.SessionSourceId == sessionSourceId)
                .FirstOrDefaultAsync(cancellationToken);
            if (device is null)
            {
                return null;
            }

            var (newToken, newHash) = MfaCrypto.NewDeviceToken();
            device.TokenHash = newHash;
            device.LastUsedDate = now;
            try
            {
                await repository.SaveAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Lost to a parallel login with the same token: it holds the rotated one, this one must not get a second.
                repository.DbContext.Entry(device).State = EntityState.Detached;
                return null;
            }
            return new MfaDeviceUse(device.Id, newToken);
        }

        /// <summary>
        /// Trusts the device a code was just entered on: a new row, saved here, and the plain token for the client. Null, with nothing written,
        /// when the company settings never remember a device.
        /// </summary>
        public async Task<MfaIssuedDevice?> CreateAsync(int userId, short sessionSourceId, ClientSideInfo clientInfo, string? ip, CancellationToken cancellationToken)
        {
            var remember = (await securityPolicy.ForUserAsync(userId, cancellationToken)).RememberDevice;
            if (remember <= TimeSpan.Zero)
            {
                return null;
            }

            var now = time.GetUtcNow().UtcDateTime;
            var (token, hash) = MfaCrypto.NewDeviceToken();
            var device = new MfaTrustedDevice
            {
                UserId = userId,
                TokenHash = hash,
                Name = DeviceName(sessionSourceId, clientInfo),
                SessionSourceId = sessionSourceId,
                CreationDate = now,
                LastUsedDate = now,
                ExpirationDate = now + remember,
            };
            repository.Create(device);
            events.Add(userId, MfaEventType.DeviceTrusted, null, ip);
            await repository.SaveAsync(cancellationToken);
            return new MfaIssuedDevice(device.Id, token);
        }

        /// <summary>Links the new session to the device it was created through, so the list can mark the current device. Saved here.</summary>
        public async Task LinkSessionAsync(int userSessionId, int deviceId, CancellationToken cancellationToken)
        {
            repository.Create(new MfaSessionTrustedDevice { UserSessionId = userSessionId, MfaTrustedDeviceId = deviceId });
            await repository.SaveAsync(cancellationToken);
        }

        /// <summary>The user's active trusted devices, most recently used first. <paramref name="currentSessionId"/> marks the current one.</summary>
        public async Task<List<MfaDeviceInfo>> ListAsync(int userId, int currentSessionId, CancellationToken cancellationToken)
        {
            var now = time.GetUtcNow().UtcDateTime;
            var links = repository.GetQueryable<MfaSessionTrustedDevice>(l => l.UserSessionId == currentSessionId);
            return await repository
                .GetQueryable<MfaTrustedDevice>(d => d.UserId == userId && d.RevokedDate == null && d.ExpirationDate > now)
                .AsNoTracking()
                .OrderByDescending(d => d.LastUsedDate)
                .Select(d => new MfaDeviceInfo(d.Id, d.Name, d.CreationDate, d.LastUsedDate, d.ExpirationDate, links.Any(l => l.MfaTrustedDeviceId == d.Id)))
                .ToListAsync(cancellationToken);
        }

        /// <summary>Revokes one of the user's devices. False when there is no such active device of theirs. Saved here.</summary>
        public async Task<bool> RevokeAsync(int userId, int deviceId, string? ip, CancellationToken cancellationToken)
        {
            var now = time.GetUtcNow().UtcDateTime;
            var revoked = await repository
                .GetQueryable<MfaTrustedDevice>(d => d.Id == deviceId && d.UserId == userId && d.RevokedDate == null)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.RevokedDate, now), cancellationToken);
            if (revoked == 0)
            {
                return false;
            }
            events.Add(userId, MfaEventType.DeviceRevoked, null, ip);
            await repository.SaveAsync(cancellationToken);
            return true;
        }

        /// <summary>
        /// Revokes all of the user's devices (password reset, enabling or disabling MFA, "forget all"). The update runs at once; the audit event
        /// is only added, so the caller's next save writes it. Returns how many were revoked.
        /// </summary>
        public async Task<int> RevokeAllAsync(int userId, string? ip, CancellationToken cancellationToken)
        {
            var now = time.GetUtcNow().UtcDateTime;
            var revoked = await repository
                .GetQueryable<MfaTrustedDevice>(d => d.UserId == userId && d.RevokedDate == null)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.RevokedDate, now), cancellationToken);
            if (revoked > 0)
            {
                events.Add(userId, MfaEventType.DeviceRevoked, null, ip);
            }
            return revoked;
        }

        /// <summary>"Forget all devices": revokes every device of the user and saves. Returns how many were revoked.</summary>
        public async Task<int> ForgetAllAsync(int userId, string? ip, CancellationToken cancellationToken)
        {
            var revoked = await RevokeAllAsync(userId, ip, cancellationToken);
            await repository.SaveAsync(cancellationToken);
            return revoked;
        }

        /// <summary>"Android app 2.4.1", "iOS app 2.4.1", "Windows app 2.4.1"; the portal is "Web browser". Built from the client info, not the user agent (for the app that is the HTTP library).</summary>
        public static string DeviceName(short sessionSourceId, ClientSideInfo info)
        {
            if (sessionSourceId == UserSessionSource.Login_Portal)
            {
                return "Web browser";
            }
            var platform = info.PlatformId switch
            {
                ClientDevicePlatform.Android => "Android",
                ClientDevicePlatform.Ios => "iOS",
                ClientDevicePlatform.Windows => "Windows",
                _ => "Mobile",
            };
            var version = new string((info.AppVersion ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            var name = version.Length == 0 ? $"{platform} app" : $"{platform} app {version}";
            return name.Length > 200 ? name[..200] : name;
        }
    }
}
