using System.Security.Cryptography;
using System.Text;
using api_server.Medias;
using api_server.Services.Feeders;
using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyMap
{
	public enum CompanyMapContextOutcome { Delta, NoChanges, Forbidden, CompanyUnavailable }

	public sealed record CompanyMapContextResult(CompanyMapContextOutcome Outcome, CompanyMapContextDelta? Delta);

	public interface ICompanyMapContextService
	{
		/// <summary>The changes to the company's map since the request's cursor, or a full snapshot (DoReloadAll).</summary>
		Task<CompanyMapContextResult> GetContextDeltaAsync(int currentUserId, int companyId, CompanyMapContextRequest request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Implements companyMapContext_spec.md: stateless, everything is found by LatestUpdate queries, plus a member-set
	/// hash comparison for the users who left. The mission context code is not involved.
	/// </summary>
	public sealed class CompanyMapContextService : ICompanyMapContextService
	{
		/// <summary>Widens the LatestUpdate queries to cover a change stamped before the cursor but committed after it.</summary>
		public static readonly TimeSpan Overlap = TimeSpan.FromSeconds(5);

		/// <summary>Map states are replaced by the next position, so a shorter margin is enough.</summary>
		public static readonly TimeSpan MapOverlap = TimeSpan.FromSeconds(1);

		/// <summary>A call taking at least this long is logged as a warning.</summary>
		public const int SlowDeltaMs = 500;

		public CompanyMapContextService(IRepository repository, MediaUrlResolver mediaUrls, IFeederHeartbeat heartbeat, ILogger<CompanyMapContextService> logger)
		{
			mRepository = repository;
			mMediaUrls = mediaUrls;
			mHeartbeat = heartbeat;
			mLogger = logger;
		}

		public async Task<CompanyMapContextResult> GetContextDeltaAsync(int currentUserId, int companyId, CompanyMapContextRequest request, CancellationToken cancellationToken)
		{
			var started = System.Diagnostics.Stopwatch.GetTimestamp();
			var outcome = "failed";
			try
			{
				// 1. The company: Active and an Account company, else 410.
				var companyOk = await mRepository.GetQueryable<Company>(c => c.Id == companyId && c.StatusId == CompanyStatus.Active && c.KindId == CompanyKind.Account)
					.AnyAsync(cancellationToken);
				if (!companyOk)
				{
					outcome = "company unavailable";
					return new(CompanyMapContextOutcome.CompanyUnavailable, null);
				}

				// 2. The caller: an Active user of this company (the token's company claim alone is not enough).
				var callerOk = await mRepository.GetQueryable<User>(u => u.Id == currentUserId && u.CompanyId == companyId && u.StatusId == UserStatus.Active)
					.AnyAsync(cancellationToken);
				if (!callerOk)
				{
					outcome = "forbidden";
					return new(CompanyMapContextOutcome.Forbidden, null);
				}

				// The icon configuration version, read before the data so a change that lands during this call shows up again next time.
				var iconConfigVersion = await api_server.MapIcons.MapIconConfigVersions.GetAsync(mRepository.DbContext, companyId, cancellationToken);

				// 3. Somebody is looking at this company: the feeders poll its accounts faster. Cheap, never throws.
				mHeartbeat.CompanyWatched(companyId);

				// 4. Cursor: read first, so anything changed after it comes again on the next call.
				var dbNow = (await mRepository.DbContext.Database
					.SqlQueryRaw<DateTime>("select now() as \"Value\"")
					.SingleAsync(cancellationToken)).ToUniversalTime();

				DateTime? since = request.DbLastUpdate is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime : null;
				var full = since == null || since.Value > dbNow;
				// Only used on an incremental update; MinValue minus a margin would throw, so a full reload gets a harmless placeholder.
				var userSince = full ? dbNow : since!.Value - Overlap;
				var mapSince = full ? dbNow : since!.Value - MapOverlap;

				// 5. The member set and its hash.
				var memberIds = await mRepository.GetQueryable<User>(u => u.CompanyId == companyId && u.StatusId == UserStatus.Active)
					.AsNoTracking()
					.Select(u => u.Id)
					.OrderBy(id => id)
					.ToListAsync(cancellationToken);
				var memberHash = hashOf(memberIds);
				var sendMembers = full || request.MemberSetHash != memberHash;

				// 6. Users: every member on a full reload; otherwise the ones changed since the cursor, any status.
				var userQuery = mRepository.GetQueryable<User>(u => u.CompanyId == companyId);
				userQuery = full
					? userQuery.Where(u => u.StatusId == UserStatus.Active)
					: userQuery.Where(u => u.LatestUpdate > userSince);
				var userRows = await userQuery.Include(u => u.AvatarImage).AsNoTracking().ToListAsync(cancellationToken);
				var users = userRows.Select(u => new MapUserDto(u, avatarUrlOf(u))).ToList();
				// Joiners and renamed users: their devices and states are sent in full, a join changes no device row.
				var changedUserIds = full ? [] : userRows.Where(u => u.StatusId == UserStatus.Active).Select(u => u.Id).ToList();

				// 7. Devices. Fleet devices belong to the company; phones belong to their (member) user.
				var deviceQuery = mRepository.GetQueryable<GpsDevice>(d =>
					(d.CompanyId == companyId && d.ProviderId != GpsDeviceProvider.Mobile)
					|| (d.ProviderId == GpsDeviceProvider.Mobile && d.UserId != null && memberIds.Contains(d.UserId.Value)));
				deviceQuery = full
					? deviceQuery.Where(d => d.StatusId == GpsDeviceStatus.Active)
					: deviceQuery.Where(d => d.LatestUpdate > userSince || (d.UserId != null && changedUserIds.Contains(d.UserId.Value)));
				var deviceRows = await deviceQuery.AsNoTracking().ToListAsync(cancellationToken);

				// 8. The current device set (Active only): map states are selected by device id, never by their own company id.
				var activeDevices = await mRepository.GetQueryable<GpsDevice>(d => d.StatusId == GpsDeviceStatus.Active && (
						(d.CompanyId == companyId && d.ProviderId != GpsDeviceProvider.Mobile)
						|| (d.ProviderId == GpsDeviceProvider.Mobile && d.UserId != null && memberIds.Contains(d.UserId.Value))))
					.AsNoTracking()
					.Select(d => new { d.Id, d.UserId })
					.ToListAsync(cancellationToken);
				var activeDeviceIds = activeDevices.Select(d => d.Id).ToList();
				var userOfDevice = activeDevices.Where(d => d.UserId != null).ToDictionary(d => d.Id, d => d.UserId!.Value);

				// 9. Privacy: a device is hidden when its own row or its user's row says private.
				var privateDeviceIds = await mRepository.GetQueryable<GpsDeviceLocationPrivacy>(p => p.PrivacyMode == 1 && activeDeviceIds.Contains(p.GpsDeviceId))
					.AsNoTracking().Select(p => p.GpsDeviceId).ToListAsync(cancellationToken);
				var privateUserIds = await mRepository.GetQueryable<UserLocationPrivacy>(p => p.PrivacyMode == 1 && memberIds.Contains(p.UserId))
					.AsNoTracking().Select(p => p.UserId).ToHashSetAsync(cancellationToken);
				var hiddenIds = privateDeviceIds.ToHashSet();
				foreach (var (deviceId, userId) in userOfDevice)
				{
					if (privateUserIds.Contains(userId)) hiddenIds.Add(deviceId);
				}

				// 10. Map states.
				List<GpsDeviceMapState> stateRows;
				if (full)
				{
					stateRows = await mRepository.GetQueryable<GpsDeviceMapState>(s => activeDeviceIds.Contains(s.GpsDeviceId) && s.StatusId == GpsDeviceMapStatus.Visible)
						.AsNoTracking().ToListAsync(cancellationToken);
				}
				else
				{
					// Devices whose privacy changed (own row, or their user's) or whose user changed are sent again in full.
					var resendIds = (await mRepository.GetQueryable<GpsDeviceLocationPrivacy>(p => p.LatestUpdate > userSince && activeDeviceIds.Contains(p.GpsDeviceId))
							.AsNoTracking().Select(p => p.GpsDeviceId).ToListAsync(cancellationToken)).ToHashSet();
					var changedPrivacyUsers = await mRepository.GetQueryable<UserLocationPrivacy>(p => p.LatestUpdate > userSince && memberIds.Contains(p.UserId))
						.AsNoTracking().Select(p => p.UserId).ToHashSetAsync(cancellationToken);
					foreach (var (deviceId, userId) in userOfDevice)
					{
						if (changedPrivacyUsers.Contains(userId) || changedUserIds.Contains(userId)) resendIds.Add(deviceId);
					}
					var resend = resendIds.ToList();
					// An invisible state is sent too, so the client drops the marker.
					stateRows = await mRepository.GetQueryable<GpsDeviceMapState>(s => activeDeviceIds.Contains(s.GpsDeviceId)
							&& (s.LatestUpdate > mapSince || resend.Contains(s.GpsDeviceId)))
						.AsNoTracking().ToListAsync(cancellationToken);
				}
				var states = stateRows.Select(s => new CompanyMapDeviceStateDto(s, hiddenIds.Contains(s.GpsDeviceId))).ToList();

				var delta = new CompanyMapContextDelta
				{
					DbLastUpdate = toUnixMs(dbNow),
					DoReloadAll = full ? true : null,
					Users = nullIfEmpty(users),
					Devices = nullIfEmpty(deviceRows.Select(d => new MapDeviceDto(d)).ToList()),
					DeviceMapStates = nullIfEmpty(states),
					MemberIds = sendMembers ? memberIds : null,
					MemberSetHash = sendMembers ? memberHash : null,
					IconConfigVersion = iconConfigVersion
				};

				// A client that sends the version it holds is told when the icons changed, even if no marker did. One that omits it is not.
				var iconsChanged = request.IconConfigVersion != null && request.IconConfigVersion != iconConfigVersion;
				var hasChanges = full || iconsChanged || delta.Users != null || delta.Devices != null || delta.DeviceMapStates != null || delta.MemberIds != null;
				outcome = full ? "full reload" : hasChanges ? "incremental" : "no changes";
				return hasChanges ? new(CompanyMapContextOutcome.Delta, delta) : new(CompanyMapContextOutcome.NoChanges, null);
			}
			catch (OperationCanceledException)
			{
				outcome = "cancelled";
				throw;
			}
			finally
			{
				var totalMs = (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
				var level = totalMs >= SlowDeltaMs ? LogLevel.Warning : LogLevel.Debug;
				mLogger.Log(level, "Company map context: company {CompanyId}, user {UserId}, {Outcome} in {TotalMs} ms",
					companyId, currentUserId, outcome, totalMs);
			}
		}

		/// <summary>A stable, opaque hash of the sorted member ids (the caller passes them sorted).</summary>
		internal static string hashOf(IReadOnlyList<int> sortedIds)
		{
			var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(',', sortedIds)));
			return Convert.ToHexString(bytes, 0, 16).ToLowerInvariant();
		}

		private string? avatarUrlOf(User user)
		{
			if (user.AvatarImage == null) return null;
			var dto = new UploadedMediaDto(user.AvatarImage);
			mMediaUrls.ApplyAbsoluteUrl(dto);
			return string.IsNullOrEmpty(dto.PreviewUrl) ? dto.Url : dto.PreviewUrl;
		}

		private static long toUnixMs(DateTime value) =>
			new DateTimeOffset(DateTime.SpecifyKind(value.ToUniversalTime(), DateTimeKind.Utc)).ToUnixTimeMilliseconds();

		private static List<T>? nullIfEmpty<T>(List<T> list) => list.Count == 0 ? null : list;

		private readonly IRepository mRepository;
		private readonly MediaUrlResolver mMediaUrls;
		private readonly IFeederHeartbeat mHeartbeat;
		private readonly ILogger mLogger;
	}
}
