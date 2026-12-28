using api_server.Auth;
using api_server.Controllers.Join.Services;
using api_server.Inventory;
using db_model.Companies;
using db_model.DemoAccounts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.DemoAccounts
{
	public enum DemoChange { Done, NotFound, Changed, WrongState }

	/// <summary>
	/// The changes of a demo's life, for the staff page and the worker. Changes of one demo run under its advisory lock. The end of a demo deletes nothing:
	/// the members are suspended, the invitations and the company code are closed and the sessions of the demo company end.
	/// </summary>
	public sealed class DemoLifecycle(IRepository repository, AuthService auth, DemoCalendar calendar, TimeProvider time)
	{
		private const int LockClass = 0x44454D4F; // "DEMO"

		private DateTime Now() => time.GetUtcNow().UtcDateTime;

		/// <summary>Waits for the demo's lock; it is held until the end of the running transaction.</summary>
		public Task LockAsync(int demoId, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {demoId})", cancellationToken);

		public void AddEvent(int demoId, short type, int? userId, string? note = null)
		{
			var now = Now();
			repository.Create(new DemoAccountEvent { DemoAccountId = demoId, TypeId = type, UserId = userId, Date = now, Note = note, LatestUpdate = now });
		}

		/// <summary>Raises the version of a changed demo.</summary>
		public void Touch(DemoAccount demo)
		{
			demo.Version++;
			demo.LatestUpdate = Now();
		}

		/// <summary>
		/// Ends a demo that is Ready. With <paramref name="userId"/> a person ends it now and gives the version they saw; without, the worker ends it and only when
		/// its last day is over.
		/// </summary>
		public async Task<DemoChange> EndAsync(int demoId, int? userId, int? version, CancellationToken cancellationToken)
		{
			var companyId = 0;
			var result = await StockTransactions.RunAsync<DemoChange>(repository, async () =>
			{
				await LockAsync(demoId, cancellationToken);
				var demo = await repository.GetQueryable<DemoAccount>(d => d.Id == demoId).SingleOrDefaultAsync(cancellationToken);
				if (demo == null) return (DemoChange.NotFound, false);
				if (version != null && demo.Version != version) return (DemoChange.Changed, false);
				if (demo.StateId != DemoState.Ready) return (DemoChange.WrongState, false);
				// Read again under the lock: somebody may have extended it.
				if (userId == null && demo.LastDay >= await calendar.TodayAsync(demo.OwnerCompanyId, cancellationToken)) return (DemoChange.WrongState, false);
				companyId = demo.CompanyId;
				demo.StateId = DemoState.Ended;
				demo.EndedDate = Now();
				demo.EndedByUserId = userId;
				Touch(demo);
				AddEvent(demo.Id, DemoEventType.Ended, userId);
				await SuspendAsync(demo, cancellationToken);
				await repository.SaveAsync(cancellationToken);
				return (DemoChange.Done, true);
			}, cancellationToken);
			if (result == DemoChange.Done) await CloseSessionsAsync(companyId, cancellationToken);
			return result;
		}

		/// <summary>For an ended demo: does again what somebody who accepted at the same moment left undone.</summary>
		public async Task RepeatEndAsync(int demoId, CancellationToken cancellationToken)
		{
			var companyId = 0;
			await StockTransactions.RunAsync<bool>(repository, async () =>
			{
				await LockAsync(demoId, cancellationToken);
				var demo = await repository.GetQueryable<DemoAccount>(d => d.Id == demoId && d.StateId == DemoState.Ended).SingleOrDefaultAsync(cancellationToken);
				if (demo == null) return (false, false);
				companyId = demo.CompanyId;
				await SuspendAsync(demo, cancellationToken);
				await repository.SaveAsync(cancellationToken);
				return (true, true);
			}, cancellationToken);
			if (companyId != 0) await CloseSessionsAsync(companyId, cancellationToken);
		}

		/// <summary>Inside the running transaction: records and suspends the active members and closes every way in.</summary>
		private async Task SuspendAsync(DemoAccount demo, CancellationToken cancellationToken)
		{
			var now = Now();
			var companyId = demo.CompanyId;
			var members = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
				&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).ToListAsync(cancellationToken);
			var recorded = await repository.GetQueryable<DemoAccountMember>(m => m.DemoAccountId == demo.Id).ToDictionaryAsync(m => m.UserId, cancellationToken);
			foreach (var member in members)
			{
				member.StatusId = User2CompanyStatus.Suspended;
				if (recorded.TryGetValue(member.UserId, out var row))
				{
					row.SuspendedDate = now;
					row.RestoredDate = null;
					row.LatestUpdate = now;
				}
				else
				{
					repository.Create(new DemoAccountMember { DemoAccountId = demo.Id, UserId = member.UserId, SuspendedDate = now, LatestUpdate = now });
				}
			}

			// Invitations, and the company code with them.
			var invitations = await repository.GetQueryable<UserJoinInvitation>(i => i.CompanyId == companyId
				&& (i.StatusId == UserJoinInvitationStatus.Active || (i.TypeId == UserJoinInvitationType.Company && i.StatusId != UserJoinInvitationStatus.Disabled)))
				.ToListAsync(cancellationToken);
			foreach (var invitation in invitations)
			{
				invitation.StatusId = invitation.TypeId == UserJoinInvitationType.Company ? UserJoinInvitationStatus.Disabled : UserJoinInvitationStatus.Cancelled;
				invitation.LatestUpdate = now;
			}

			var requests = await repository.GetQueryable<UserJoinRequest>(r => r.CompanyId == companyId && r.StatusId == UserJoinRequestStatus.RequestedByUser)
				.ToListAsync(cancellationToken);
			foreach (var request in requests) request.StatusId = UserJoinRequestStatus.Cancelled;

			await ReturnAsync(companyId, cancellationToken);
		}

		/// <summary>
		/// Whoever still has the demo as current company goes back to another company they are a member of: not an archived one and not a demo that is not running,
		/// the one joined last first. Without such a company it is the public company, the one approved use of it.
		/// </summary>
		private async Task ReturnAsync(int companyId, CancellationToken cancellationToken)
		{
			var userIds = await repository.GetQueryable<User>(u => u.CompanyId == companyId).Select(u => u.Id).ToListAsync(cancellationToken);
			if (userIds.Count == 0) return;
			var stopped = repository.GetQueryable<DemoAccount>(d => d.StateId != DemoState.Ready).Select(d => d.CompanyId);
			var open = repository.GetQueryable<Company>(c => c.StatusId != CompanyStatus.Archived && !stopped.Contains(c.Id)).Select(c => c.Id);
			var memberships = await repository.GetQueryable<User2Company>(m => userIds.Contains(m.UserId) && m.CompanyId != companyId
					&& m.CompanyId != CompanyConsts.PublicCompanyId && open.Contains(m.CompanyId))
				.AsNoTracking().ToListAsync(cancellationToken);
			var own = memberships.Where(m => JoinMembership.IsMember(m.StatusId)).GroupBy(m => m.UserId)
				.ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.JoinedDate).ThenByDescending(m => m.CompanyId).First().CompanyId);

			foreach (var group in userIds.GroupBy(id => own.GetValueOrDefault(id, CompanyConsts.PublicCompanyId)))
			{
				var ids = group.ToList();
				var target = group.Key;
				// Only where the demo is still the current company: somebody may change company at the same moment.
				await repository.GetQueryable<User>(u => ids.Contains(u.Id) && u.CompanyId == companyId)
					.ExecuteUpdateAsync(set => set.SetProperty(u => u.CompanyId, target), cancellationToken);
			}
		}

		/// <summary>Ends the active sessions of the demo company; sessions of the same people in other companies stay.</summary>
		public async Task CloseSessionsAsync(int companyId, CancellationToken cancellationToken)
		{
			// Never with an empty key: that would end some other session.
			var keys = await repository.GetQueryable<UserSession>(s => s.CompanyId == companyId && s.StatusId == UserSessionStatus.Active
					&& s.SessionKey != null && s.SessionKey != "")
				.AsNoTracking().Select(s => s.SessionKey).ToListAsync(cancellationToken);
			foreach (var key in keys)
			{
				if (!string.IsNullOrEmpty(key)) await auth.LogoutAsync(key, cancellationToken);
			}
		}

		/// <summary>Adds the days of the settings; an ended demo starts again from today and gets back the members its end suspended.</summary>
		public Task<DemoChange> ExtendAsync(int demoId, int userId, int version, int days, CancellationToken cancellationToken) =>
			StockTransactions.RunAsync<DemoChange>(repository, async () =>
			{
				await LockAsync(demoId, cancellationToken);
				var demo = await repository.GetQueryable<DemoAccount>(d => d.Id == demoId).SingleOrDefaultAsync(cancellationToken);
				if (demo == null) return (DemoChange.NotFound, false);
				if (demo.Version != version) return (DemoChange.Changed, false);
				if (demo.StateId == DemoState.Ready)
				{
					demo.LastDay = demo.LastDay.AddDays(days);
				}
				else if (demo.StateId == DemoState.Ended)
				{
					demo.LastDay = (await calendar.TodayAsync(demo.OwnerCompanyId, cancellationToken)).AddDays(days);
					demo.StateId = DemoState.Ready;
					demo.EndedDate = null;
					demo.EndedByUserId = null;
					await RestoreAsync(demo, cancellationToken);
				}
				else
				{
					return (DemoChange.WrongState, false);
				}
				Touch(demo);
				AddEvent(demo.Id, DemoEventType.Extended, userId, $"{days} days");
				await repository.SaveAsync(cancellationToken);
				return (DemoChange.Done, true);
			}, cancellationToken);

		/// <summary>A person who is now a member of another company stays there.</summary>
		private async Task RestoreAsync(DemoAccount demo, CancellationToken cancellationToken)
		{
			var now = Now();
			var companyId = demo.CompanyId;
			var rows = await repository.GetQueryable<DemoAccountMember>(m => m.DemoAccountId == demo.Id && m.RestoredDate == null).ToListAsync(cancellationToken);
			var userIds = rows.Select(r => r.UserId).ToList();
			var memberships = await repository.GetQueryable<User2Company>(m => userIds.Contains(m.UserId)).ToListAsync(cancellationToken);
			foreach (var row in rows)
			{
				var own = memberships.FirstOrDefault(m => m.UserId == row.UserId && m.CompanyId == companyId);
				if (own == null || own.StatusId != User2CompanyStatus.Suspended) continue;
				if (memberships.Any(m => m.UserId == row.UserId && m.CompanyId != companyId && m.CompanyId != CompanyConsts.PublicCompanyId && JoinMembership.IsMember(m.StatusId))) continue;
				own.StatusId = User2CompanyStatus.Active;
				row.RestoredDate = now;
				row.LatestUpdate = now;
				// As when somebody joins a company: it becomes the current one, and the next sign-in opens it.
				var user = await repository.GetQueryable<User>(u => u.Id == row.UserId).SingleOrDefaultAsync(cancellationToken);
				if (user != null) user.CompanyId = companyId;
				var sessions = await repository.GetQueryable<UserSession>(s => s.UserId == row.UserId && s.StatusId == UserSessionStatus.Active).ToListAsync(cancellationToken);
				foreach (var session in sessions) session.StatusId = UserSessionStatus.ClosedByJoinedCompany;
			}
		}

		/// <summary>A demo that could not be made: Failed, and its company archived. Only while it is still being created.</summary>
		public Task FailAsync(int demoId, int? userId, CancellationToken cancellationToken)
		{
			// Whatever the failed step left tracked is not saved.
			repository.DbContext.ChangeTracker.Clear();
			return StockTransactions.RunAsync<bool>(repository, async () =>
			{
				await LockAsync(demoId, cancellationToken);
				var demo = await repository.GetQueryable<DemoAccount>(d => d.Id == demoId && d.StateId == DemoState.Creating).SingleOrDefaultAsync(cancellationToken);
				if (demo == null) return (false, false);
				var company = await repository.GetQueryable<Company>(c => c.Id == demo.CompanyId).SingleAsync(cancellationToken);
				company.StatusId = CompanyStatus.Archived;
				company.LatestUpdate = Now();
				demo.StateId = DemoState.Failed;
				Touch(demo);
				AddEvent(demo.Id, DemoEventType.Failed, userId);
				await repository.SaveAsync(cancellationToken);
				return (true, true);
			}, cancellationToken);
		}
	}
}
