using api_server.Controllers.MapData.Dto;
using api_server.Controllers.Missions.Dto;
using api_server.Medias;
using api_server.Messages;
using api_server.Users;
using db_model.Map;
using db_model.Messages;
using db_model.Missions;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Missions
{
	public enum MissionContextDeltaOutcome { Delta, NoChanges, CompanyUnavailable }

	public sealed record MissionContextDeltaResult(MissionContextDeltaOutcome Outcome, MissionContextDelta? Delta);

	public interface IMissionContextService
	{
		/// <summary>
		/// The changes to the mission context since <see cref="MissionContextDeltaRequest.DbLastUpdate"/>, or a full
		/// snapshot (DoReloadAll) when that cursor is missing or older than the company's context.
		/// </summary>
		Task<MissionContextDeltaResult> GetContextDeltaAsync(int currentUserId, int companyId, MissionContextDeltaRequest request, CancellationToken cancellationToken);
	}

	/// <summary>Implements GetContextDelta of missionContextService_final.md.</summary>
	public sealed class MissionContextService : IMissionContextService
	{
		/// <summary>Widens the member comparison to cover a change committed before the cursor but reported after it.</summary>
		public static readonly TimeSpan ReportLag = TimeSpan.FromSeconds(1);

		/// <summary>A call taking at least this long is logged as a warning with its per-step timings.</summary>
		public const int SlowDeltaMs = 500;

		public MissionContextService(IMissionContextStore store, IRepository repository, MediaUrlResolver mediaUrls, ILogger<MissionContextService> logger)
		{
			mStore = store;
			mRepository = repository;
			mMediaUrls = mediaUrls;
			mLogger = logger;
		}

		public async Task<MissionContextDeltaResult> GetContextDeltaAsync(int currentUserId, int companyId, MissionContextDeltaRequest request, CancellationToken cancellationToken)
		{
			var timer = new StepTimer();
			var outcome = "failed";
			try
			{
				// 1. Cursor: read first, so anything changed after it comes again on the next call.
				var dbNow = (await mRepository.DbContext.Database
					.SqlQueryRaw<DateTime>("select now() as \"Value\"")
					.SingleAsync(cancellationToken)).ToUniversalTime();
				timer.Mark("cursor");

				// 2. Every event reported so far is applied.
				await mStore.WaitForQueueAsync(cancellationToken);
				timer.Mark("queue");

				// 3. Snapshot.
				var snapshot = await mStore.GetCompanyContextSnapshotAsync(companyId, dbNow, mRepository, cancellationToken);
				timer.Mark("snapshot", snapshot?.Members.Count);
				if (snapshot == null)
				{
					outcome = "company unavailable";
					return new(MissionContextDeltaOutcome.CompanyUnavailable, null);
				}

				var delta = new MissionContextDelta { DbLastUpdate = toUnixMs(dbNow) };
				DateTime? since = request.DbLastUpdate is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime : null;

				// 4. Mode.
				if (since == null || since.Value < snapshot.CreatedAt)
				{
					await fillFullAsync(delta, currentUserId, companyId, snapshot, timer, cancellationToken);
					outcome = "full reload";
					return new(MissionContextDeltaOutcome.Delta, delta);
				}

				var hasChanges = await fillIncrementalAsync(delta, currentUserId, companyId, snapshot, since.Value, timer, cancellationToken);
				outcome = hasChanges ? "incremental" : "no changes";
				return hasChanges ? new(MissionContextDeltaOutcome.Delta, delta) : new(MissionContextDeltaOutcome.NoChanges, null);
			}
			catch (OperationCanceledException)
			{
				outcome = "cancelled";
				throw;
			}
			finally
			{
				var totalMs = timer.TotalMs;
				var level = totalMs >= SlowDeltaMs ? LogLevel.Warning : LogLevel.Debug;
				mLogger.Log(level, "Mission context delta: company {CompanyId}, user {UserId}, {Outcome} in {TotalMs} ms: {Steps}",
					companyId, currentUserId, outcome, totalMs, timer.ToString());
			}
		}

		private async Task fillFullAsync(MissionContextDelta delta, int currentUserId, int companyId, CompanyContextSnapshot snapshot, StepTimer timer, CancellationToken cancellationToken)
		{
			delta.DoReloadAll = true;

			var activeMembers = snapshot.Members.Where(m => m.Value.IsMember).ToList();
			var activeUserIds = activeMembers.Select(m => m.Key).ToList();
			// The current user's own records are never loaded; only messages involve them.
			var otherUserIds = activeUserIds.Where(id => id != currentUserId).ToList();
			var deviceIds = deviceIdsOf(snapshot, otherUserIds);

			delta.MemberUsers = activeMembers.Select(m => toMemberDto(m.Key, m.Value)).ToList();
			delta.Users = await loadUsersAsync(otherUserIds, null, cancellationToken);
			timer.Mark("users", delta.Users.Count);

			delta.UserLocationPrivacies = await mRepository.GetQueryable<UserLocationPrivacy>(p => otherUserIds.Contains(p.UserId))
				.AsNoTracking()
				.Select(p => new UserLocationPrivacyDto(p))
				.ToListAsync(cancellationToken);
			timer.Mark("privacies", delta.UserLocationPrivacies.Count);

			delta.GpsDeviceMapStates = await mRepository.GetQueryable<GpsDeviceMapState>(s => deviceIds.Contains(s.GpsDeviceId))
				.AsNoTracking()
				.Select(s => new GpsDeviceMapStateDto(s))
				.ToListAsync(cancellationToken);
			timer.Mark("mapStates", delta.GpsDeviceMapStates.Count);

			if (snapshot.MissionId is int missionId)
			{
				delta.MissionPrimaryTargetUser = await mRepository.GetQueryable<MissionPrimaryTargetUser>(t =>
						t.MissionId == missionId && t.TargetUserId != null && t.StatusId == MissionPrimaryTargetUserStatus.Active)
					.AsNoTracking()
					.Select(t => new MissionPrimaryTargetUserDto(t))
					.FirstOrDefaultAsync(cancellationToken);
				timer.Mark("target", delta.MissionPrimaryTargetUser == null ? 0 : 1);
			}

			delta.UserEmergencyAlerts = await mRepository.GetQueryable<UserEmergencyAlert>(a => otherUserIds.Contains(a.UserId) && a.StatusId == UserEmergencyAlertStatus.Active)
				.AsNoTracking()
				.Select(a => new UserEmergencyAlertDto(a))
				.ToListAsync(cancellationToken);
			timer.Mark("alerts", delta.UserEmergencyAlerts.Count);

			delta.UserMessages = await loadMessagesAsync(visibleMessages(currentUserId, companyId, activeUserIds), currentUserId, cancellationToken);
			timer.Mark("messages", delta.UserMessages.Count);
		}

		/// <summary>Fills only what changed since <paramref name="since"/>; false when nothing did.</summary>
		private async Task<bool> fillIncrementalAsync(MissionContextDelta delta, int currentUserId, int companyId, CompanyContextSnapshot snapshot, DateTime since, StepTimer timer, CancellationToken cancellationToken)
		{
			var activeUserIds = snapshot.Members.Where(m => m.Value.IsMember).Select(m => m.Key).ToList();

			// Members: joins and leaves since the cursor, widened by ReportLag.
			var memberSince = since - ReportLag;
			var changedMembers = memberSince < snapshot.LatestUpdate
				? snapshot.Members.Where(m => m.Value.ChangedSince > memberSince).ToList()
				: [];
			var newMemberIds = changedMembers.Where(m => m.Value.IsMember).Select(m => m.Key).ToHashSet();
			// Messages of every new member (the current user included) are reloaded.
			var newMessageUserIds = newMemberIds.ToList();
			// The current user's own records are never loaded; only messages involve them.
			newMemberIds.Remove(currentUserId);
			var steadyIds = activeUserIds.Where(id => id != currentUserId && !newMemberIds.Contains(id)).ToList();
			var newMemberIdList = newMemberIds.ToList();

			var newDeviceIds = deviceIdsOf(snapshot, newMemberIds);
			var steadyDeviceIds = deviceIdsOf(snapshot, steadyIds);
			timer.Mark("members", changedMembers.Count);

			// Primary target: any change, also a cleared or Cancelled one.
			MissionPrimaryTargetUserDto? target = null;
			if (snapshot.MissionId is int missionId)
			{
				target = await mRepository.GetQueryable<MissionPrimaryTargetUser>(t => t.MissionId == missionId && t.LatestUpdate > since)
					.AsNoTracking()
					.Select(t => new MissionPrimaryTargetUserDto(t))
					.FirstOrDefaultAsync(cancellationToken);
				timer.Mark("target", target == null ? 0 : 1);
			}

			// Users: new members in full, steady members if changed, the primary target user if the target changed.
			var fullUserIds = newMemberIds.ToHashSet();
			if (target?.TargetUserId is int targetUserId && targetUserId != currentUserId) fullUserIds.Add(targetUserId);
			var users = await loadUsersAsync(fullUserIds.ToList(), null, cancellationToken);
			users.AddRange(await loadUsersAsync(steadyIds.Where(id => !fullUserIds.Contains(id)).ToList(), since, cancellationToken));
			timer.Mark("users", users.Count);

			var privacies = await mRepository.GetQueryable<UserLocationPrivacy>(p =>
					newMemberIdList.Contains(p.UserId) || (steadyIds.Contains(p.UserId) && p.LatestUpdate > since))
				.AsNoTracking()
				.Select(p => new UserLocationPrivacyDto(p))
				.ToListAsync(cancellationToken);
			timer.Mark("privacies", privacies.Count);

			var mapStates = await mRepository.GetQueryable<GpsDeviceMapState>(s =>
					newDeviceIds.Contains(s.GpsDeviceId) || (steadyDeviceIds.Contains(s.GpsDeviceId) && s.LatestUpdate > since))
				.AsNoTracking()
				.Select(s => new GpsDeviceMapStateDto(s))
				.ToListAsync(cancellationToken);
			timer.Mark("mapStates", mapStates.Count);

			// Alerts: Active ones of new members, and every changed one of steady members whatever its status;
			// the client reads StatusId to drop alerts that are no longer active.
			var alerts = await mRepository.GetQueryable<UserEmergencyAlert>(a =>
					(newMemberIdList.Contains(a.UserId) && a.StatusId == UserEmergencyAlertStatus.Active)
					|| (steadyIds.Contains(a.UserId) && a.LatestUpdate > since))
				.AsNoTracking()
				.Select(a => new UserEmergencyAlertDto(a))
				.ToListAsync(cancellationToken);
			timer.Mark("alerts", alerts.Count);

			// Messages: changed since the cursor (or read by the current user since then), plus all messages of new members.
			var messages = await loadMessagesAsync(
				visibleMessages(currentUserId, companyId, activeUserIds).Where(m =>
					m.LatestUpdate > since
					|| m.UserMessage2Users.Any(r => r.UserId == currentUserId && r.LatestUpdate > since)
					|| newMessageUserIds.Contains(m.UserId)
					|| (m.ToUserId != null && newMessageUserIds.Contains(m.ToUserId.Value))),
				currentUserId,
				cancellationToken);
			timer.Mark("messages", messages.Count);

			delta.MemberUsers = nullIfEmpty(changedMembers.Select(m => toMemberDto(m.Key, m.Value)).ToList());
			delta.Users = nullIfEmpty(users);
			delta.UserLocationPrivacies = nullIfEmpty(privacies);
			delta.GpsDeviceMapStates = nullIfEmpty(mapStates);
			delta.MissionPrimaryTargetUser = target;
			delta.UserEmergencyAlerts = nullIfEmpty(alerts);
			delta.UserMessages = nullIfEmpty(messages);

			return delta.MemberUsers != null || delta.Users != null || delta.UserLocationPrivacies != null
				|| delta.GpsDeviceMapStates != null || delta.MissionPrimaryTargetUser != null
				|| delta.UserEmergencyAlerts != null || delta.UserMessages != null;
		}

		/// <summary>Messages the current user may see, restricted to active members as sender and recipient.</summary>
		private IQueryable<UserMessage> visibleMessages(int currentUserId, int companyId, List<int> activeUserIds)
		{
			return mRepository.GetQueryable<UserMessage>(m =>
				m.CompanyId == companyId
				&& m.StatusId == UserMessageStatus.Active
				&& (m.ToUserId == null || m.ToUserId == currentUserId || m.UserId == currentUserId)
				&& activeUserIds.Contains(m.UserId)
				&& (m.ToUserId == null || activeUserIds.Contains(m.ToUserId.Value)));
		}

		private static async Task<List<UserMessageWithReadStatusDto>> loadMessagesAsync(IQueryable<UserMessage> query, int currentUserId, CancellationToken cancellationToken)
		{
			var rows = await query
				.AsNoTracking()
				.Select(m => new
				{
					Message = m,
					ReadStatusId = m.UserMessage2Users.Where(r => r.UserId == currentUserId).Select(r => (short?)r.StatusId).FirstOrDefault()
				})
				.ToListAsync(cancellationToken);
			return rows.Select(r => new UserMessageWithReadStatusDto(r.Message) { UserReadStatusId = r.ReadStatusId }).ToList();
		}

		/// <summary>The users with the given ids; with <paramref name="since"/>, only those changed after it.</summary>
		private async Task<List<UserDto>> loadUsersAsync(List<int> userIds, DateTime? since, CancellationToken cancellationToken)
		{
			if (userIds.Count == 0) return [];
			var query = mRepository.GetQueryable<User>(u => userIds.Contains(u.Id));
			if (since is DateTime s) query = query.Where(u => u.LatestUpdate > s);
			var users = await query
				.Include(u => u.AvatarImage)
				.Include(u => u.GovIDImage)
				.AsNoTracking()
				.ToListAsync(cancellationToken);
			return users.Select(u =>
			{
				var dto = new UserDto(u);
				mMediaUrls.ApplyAbsoluteUrl(dto.AvatarImage);
				mMediaUrls.ApplyAbsoluteUrl(dto.GovIDImage);
				return dto;
			}).ToList();
		}

		private static List<int> deviceIdsOf(CompanyContextSnapshot snapshot, IEnumerable<int> userIds)
		{
			return userIds
				.Select(id => snapshot.Members.TryGetValue(id, out var m) ? m.GpsDeviceId : null)
				.Where(d => d != null)
				.Select(d => d!.Value)
				.ToList();
		}

		private static MissionMemberDto toMemberDto(int userId, MissionMemberState state) => new()
		{
			UserId = userId,
			GpsDeviceId = state.GpsDeviceId,
			MemberChangedSince = toUnixMs(state.ChangedSince),
			IsMember = state.IsMember
		};

		private static long toUnixMs(DateTime value) =>
			new DateTimeOffset(DateTime.SpecifyKind(value.ToUniversalTime(), DateTimeKind.Utc)).ToUnixTimeMilliseconds();

		private static List<T>? nullIfEmpty<T>(List<T> list) => list.Count == 0 ? null : list;

		/// <summary>Collects how long each step of one call took, e.g. "cursor 2 ms, queue 0 ms, users(5) 40 ms".</summary>
		private sealed class StepTimer
		{
			/// <summary>Records the time since the previous mark under <paramref name="step"/>, with an optional row count.</summary>
			public void Mark(string step, int? count = null)
			{
				var now = System.Diagnostics.Stopwatch.GetTimestamp();
				var ms = (long)System.Diagnostics.Stopwatch.GetElapsedTime(mLast, now).TotalMilliseconds;
				mLast = now;
				mSteps.Add(count == null ? $"{step} {ms} ms" : $"{step}({count}) {ms} ms");
			}

			public long TotalMs => (long)System.Diagnostics.Stopwatch.GetElapsedTime(mStart).TotalMilliseconds;

			public override string ToString() => mSteps.Count == 0 ? "no steps finished" : string.Join(", ", mSteps);

			private readonly long mStart = System.Diagnostics.Stopwatch.GetTimestamp();
			private long mLast = System.Diagnostics.Stopwatch.GetTimestamp();
			private readonly List<string> mSteps = new();
		}

		private readonly IMissionContextStore mStore;
		private readonly IRepository mRepository;
		private readonly MediaUrlResolver mMediaUrls;
		private readonly ILogger mLogger;
	}
}
