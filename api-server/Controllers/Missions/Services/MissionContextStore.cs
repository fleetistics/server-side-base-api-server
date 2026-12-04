using db_model.Companies;
using db_model.Gps;
using db_model.Missions;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Threading.Channels;

namespace api_server.Missions
{
	/// <summary>Membership of one user in a company context, as last reported (see missionContextService_final.md).</summary>
	public sealed record MissionMemberState(int? GpsDeviceId, bool IsMember, DateTime ChangedSince);

	/// <summary>A copy of a company context, safe to read without the company lock.</summary>
	public sealed class CompanyContextSnapshot
	{
		public required DateTime CreatedAt { get; init; }
		public required DateTime LatestUpdate { get; init; }
		public required int? MissionId { get; init; }
		public required IReadOnlyDictionary<int, MissionMemberState> Members { get; init; }
	}

	public interface IMissionContextStore
	{
		/// <summary>
		/// Queues a membership change. Call it after the change is committed; <paramref name="dbTime"/> is the
		/// LatestUpdate written by that change. Fire-and-forget: it never blocks and never throws.
		/// </summary>
		void ReportMemberChanged(int companyId, int userId, int? gpsDeviceId, bool isMember, DateTime dbTime);

		/// <summary>Drops the company's context and remembers the company as closed, so it never gets a context again.</summary>
		Task CloseCompanyAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>Returns once every event reported before this call has been applied.</summary>
		Task WaitForQueueAsync(CancellationToken cancellationToken);

		/// <summary>
		/// A copy of the company's context, building it first if needed (with <paramref name="dbNow"/> as its CreatedAt).
		/// Null when the company is closed, missing or not Active.
		/// </summary>
		Task<CompanyContextSnapshot?> GetCompanyContextSnapshotAsync(int companyId, DateTime dbNow, IRepository repository, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Keeps, per company, who joined and who left and when, so a mission client can be told about removals that a
	/// LatestUpdate query cannot find. Membership changes arrive through one in-process queue drained by a single
	/// worker; everything else in the mission context is read from the database by <see cref="MissionContextService"/>.
	/// </summary>
	public sealed class MissionContextStore : BackgroundService, IMissionContextStore
	{
		/// <summary>How many closed companies are remembered.</summary>
		public const int ClosedCompaniesCount = 10;

		/// <summary>A wait for the company lock at least this long is logged as a warning.</summary>
		public const int SlowLockWaitMs = 200;

		public MissionContextStore(ILogger<MissionContextStore> logger)
		{
			mLogger = logger;
		}

		public void ReportMemberChanged(int companyId, int userId, int? gpsDeviceId, bool isMember, DateTime dbTime)
		{
			Interlocked.Increment(ref mEnqueued);
			if (!mQueue.Writer.TryWrite(new MemberChangedEvent(companyId, userId, gpsDeviceId, isMember, dbTime.ToUniversalTime())))
			{
				// Only happens once the host is stopping.
				Interlocked.Decrement(ref mEnqueued);
			}
		}

		public async Task CloseCompanyAsync(int companyId, CancellationToken cancellationToken)
		{
			using (await lockCompanyAsync(companyId, "close", cancellationToken))
			{
				mContexts.TryRemove(companyId, out _);
				lock (mClosedCompanies)
				{
					if (!mClosedCompanies.Any(c => c.CompanyId == companyId))
					{
						mClosedCompanies.Enqueue((companyId, DateTime.UtcNow));
						while (mClosedCompanies.Count > ClosedCompaniesCount) mClosedCompanies.Dequeue();
					}
				}
			}
		}

		public async Task WaitForQueueAsync(CancellationToken cancellationToken)
		{
			if (Volatile.Read(ref mProcessed) >= Volatile.Read(ref mEnqueued)) return;
			var barrier = new Barrier(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
			if (!mQueue.Writer.TryWrite(barrier)) return;
			await barrier.Done.Task.WaitAsync(cancellationToken);
		}

		public async Task<CompanyContextSnapshot?> GetCompanyContextSnapshotAsync(int companyId, DateTime dbNow, IRepository repository, CancellationToken cancellationToken)
		{
			using (await lockCompanyAsync(companyId, "snapshot", cancellationToken))
			{
				if (isClosed(companyId)) return null;
				if (!mContexts.TryGetValue(companyId, out var context))
				{
					setHolder(companyId, "build");
					var started = System.Diagnostics.Stopwatch.GetTimestamp();
					context = await buildAsync(companyId, dbNow.ToUniversalTime(), repository, cancellationToken);
					mLogger.LogInformation("Mission context: built company {CompanyId} in {Ms} ms ({Result})",
						companyId, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
						context == null ? "company missing or not active" : $"{context.Members.Count} members, mission {context.MissionId}");
					if (context == null) return null;
					mContexts[companyId] = context;
				}
				return new CompanyContextSnapshot
				{
					CreatedAt = context.CreatedAt,
					LatestUpdate = context.LatestUpdate,
					MissionId = context.MissionId,
					Members = new Dictionary<int, MissionMemberState>(context.Members)
				};
			}
		}

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			try
			{
				await foreach (var item in mQueue.Reader.ReadAllAsync(stoppingToken))
				{
					switch (item)
					{
						case MemberChangedEvent e:
							try
							{
								using (await lockCompanyAsync(e.CompanyId, "apply member change", stoppingToken))
								{
									if (mContexts.TryGetValue(e.CompanyId, out var context)) apply(context, e);
								}
							}
							catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
							{
								return;
							}
							catch (Exception ex)
							{
								mLogger.LogError(ex, "Mission context: failed to apply member change of user {UserId} in company {CompanyId}", e.UserId, e.CompanyId);
							}
							finally
							{
								Interlocked.Increment(ref mProcessed);
							}
							break;
						case Barrier b:
							b.Done.TrySetResult();
							break;
					}
				}
			}
			catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
			{
			}
		}

		private static void apply(CompanyContext context, MemberChangedEvent e)
		{
			if (e.DbTime > context.LatestUpdate) context.LatestUpdate = e.DbTime;

			context.Members.TryGetValue(e.UserId, out var current);
			// Stale-event rule: an older event never overwrites a newer state.
			if (current != null && e.DbTime < current.ChangedSince) return;
			// A null device in the event never clears a stored one.
			context.Members[e.UserId] = new MissionMemberState(e.GpsDeviceId ?? current?.GpsDeviceId, e.IsMember, e.DbTime);
		}

		private static async Task<CompanyContext?> buildAsync(int companyId, DateTime createdAt, IRepository repository, CancellationToken cancellationToken)
		{
			var companyActive = await repository.GetQueryable<Company>(c => c.Id == companyId && c.StatusId == CompanyStatus.Active).AnyAsync(cancellationToken);
			if (!companyActive) return null;

			var missionId = await repository.GetQueryable<Mission>(m => m.CompanyId == companyId && m.StatusId == MissionStatus.Active)
				.Select(m => (int?)m.Id)
				.FirstOrDefaultAsync(cancellationToken);

			var users = await repository.GetQueryable<User>(u => u.CompanyId == companyId && u.StatusId == UserStatus.Active)
				.Select(u => new { u.Id, u.LatestUpdate })
				.ToListAsync(cancellationToken);
			var userIds = users.Select(u => u.Id).ToList();

			// One device per user: the active one updated last.
			var devices = await repository.GetQueryable<GpsDevice>(d => d.UserId != null && userIds.Contains(d.UserId.Value) && d.StatusId == GpsDeviceStatus.Active)
				.Select(d => new { d.Id, UserId = d.UserId!.Value, d.LatestUpdate })
				.ToListAsync(cancellationToken);
			var deviceByUser = devices
				.GroupBy(d => d.UserId)
				.ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.LatestUpdate).ThenByDescending(d => d.Id).First().Id);

			var context = new CompanyContext
			{
				CreatedAt = createdAt,
				LatestUpdate = createdAt,
				MissionId = missionId
			};
			foreach (var user in users)
			{
				context.Members[user.Id] = new MissionMemberState(
					deviceByUser.TryGetValue(user.Id, out var deviceId) ? deviceId : null,
					IsMember: true,
					ChangedSince: user.LatestUpdate.ToUniversalTime());
			}
			return context;
		}

		/// <summary>
		/// Takes the company lock and logs how long that took: a warning when it was slow, with what held the lock
		/// when the wait started, and an information line when the caller gave up while waiting.
		/// </summary>
		private async Task<IDisposable> lockCompanyAsync(int companyId, string purpose, CancellationToken cancellationToken)
		{
			var heldBy = mHolders.TryGetValue(companyId, out var holder)
				? $"{holder.Purpose} for {(long)(DateTime.UtcNow - holder.Since).TotalMilliseconds} ms"
				: "nobody";
			var started = System.Diagnostics.Stopwatch.GetTimestamp();
			IDisposable handle;
			try
			{
				handle = await mCompanyLock.LockAsync(companyId, cancellationToken);
			}
			catch (OperationCanceledException)
			{
				mLogger.LogInformation("Mission context: {Purpose} of company {CompanyId} cancelled after waiting {Ms} ms for the lock (held by {HeldBy} when the wait started)",
					purpose, companyId, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, heldBy);
				throw;
			}
			var waitedMs = (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
			if (waitedMs >= SlowLockWaitMs)
			{
				mLogger.LogWarning("Mission context: {Purpose} of company {CompanyId} waited {Ms} ms for the lock (held by {HeldBy} when the wait started)",
					purpose, companyId, waitedMs, heldBy);
			}
			else
			{
				mLogger.LogDebug("Mission context: {Purpose} of company {CompanyId} waited {Ms} ms for the lock", purpose, companyId, waitedMs);
			}
			setHolder(companyId, purpose);
			return new HolderRelease(this, companyId, handle);
		}

		private void setHolder(int companyId, string purpose) => mHolders[companyId] = (purpose, DateTime.UtcNow);

		/// <summary>Clears the recorded holder, then releases the lock.</summary>
		private sealed class HolderRelease : IDisposable
		{
			public HolderRelease(MissionContextStore owner, int companyId, IDisposable handle)
			{
				mOwner = owner;
				mCompanyId = companyId;
				mHandle = handle;
			}

			public void Dispose()
			{
				mOwner.mHolders.TryRemove(mCompanyId, out _);
				mHandle.Dispose();
			}

			private readonly MissionContextStore mOwner;
			private readonly int mCompanyId;
			private readonly IDisposable mHandle;
		}

		private bool isClosed(int companyId)
		{
			lock (mClosedCompanies) return mClosedCompanies.Any(c => c.CompanyId == companyId);
		}

		private sealed class CompanyContext
		{
			public required DateTime CreatedAt { get; init; }
			public DateTime LatestUpdate { get; set; }
			public required int? MissionId { get; init; }
			public Dictionary<int, MissionMemberState> Members { get; } = new();
		}

		private abstract record QueueItem;
		private sealed record MemberChangedEvent(int CompanyId, int UserId, int? GpsDeviceId, bool IsMember, DateTime DbTime) : QueueItem;
		private sealed record Barrier(TaskCompletionSource Done) : QueueItem;

		private readonly Channel<QueueItem> mQueue = Channel.CreateUnbounded<QueueItem>(new UnboundedChannelOptions { SingleReader = true });
		private readonly ConcurrentDictionary<int, CompanyContext> mContexts = new();
		private readonly KeyedAsyncLock<int> mCompanyLock = new();
		/// <summary>What currently holds each company lock and since when; diagnostics only.</summary>
		private readonly ConcurrentDictionary<int, (string Purpose, DateTime Since)> mHolders = new();
		private readonly Queue<(int CompanyId, DateTime ClosedAt)> mClosedCompanies = new();
		private readonly ILogger mLogger;
		private long mEnqueued;
		private long mProcessed;
	}
}
