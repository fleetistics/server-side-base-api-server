using System.Text.Json;
using api_server.AuditLogs;
using api_server.Auth;
using db_model.AuditLogs;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.AccountAccess
{
	public enum SignOutOutcome { Done, SessionNotFound, SessionEnded, CurrentSession, DeviceSession }

	public interface IAccountAccessService
	{
		Task<AccountSessionPageDto> SessionsAsync(int companyId, int currentSessionId, string? search, int page, CancellationToken cancellationToken);
		Task<SignOutOutcome> SignOutAsync(int companyId, int userId, int currentSessionId, int sessionId, CancellationToken cancellationToken);
		/// <summary>How many were ended; null when the session of the caller has ended.</summary>
		Task<int?> SignOutOthersAsync(int companyId, int userId, int currentSessionId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The sessions of a company and ending them. A session ends through <see cref="AuthService.LogoutAsync"/>, as a sign-out of its own would; keys never
	/// leave this service. A device that signs in by itself has no key and cannot be ended here: a sign-out without a key would hit another such session.
	/// </summary>
	public sealed class AccountAccessService(IRepository repository, AuthService auth, IOptions<JwtOptions> jwt, TimeProvider time) : IAccountAccessService
	{
		private const int PageSize = 20;

		// The same rule as "Active sessions" of the Security page: a session that simply ran out can still have the status Active.
		private IQueryable<UserSession> Active(int companyId)
		{
			var now = time.GetUtcNow().UtcDateTime;
			return repository.GetQueryable<UserSession>(s => s.CompanyId == companyId && s.StatusId == UserSessionStatus.Active && s.Token.ExpirationTime > now).AsNoTracking();
		}

		private IQueryable<UserSession> Others(int companyId, int currentSessionId) =>
			Active(companyId).Where(s => s.Id != currentSessionId && s.SessionKey != null && s.SessionKey != "");

		public async Task<AccountSessionPageDto> SessionsAsync(int companyId, int currentSessionId, string? search, int page, CancellationToken cancellationToken)
		{
			var rows = from s in Active(companyId)
				join u in repository.GetQueryable<User>().AsNoTracking() on s.UserId equals u.Id
				select new { s, u.DisplayName };
			var all = await rows.CountAsync(cancellationToken);
			var total = all;
			if (!string.IsNullOrWhiteSpace(search))
			{
				var term = search.Trim().ToLower();
				rows = rows.Where(r => EF.Functions.Collate(r.DisplayName, "default").ToLower().Contains(term));
				total = await rows.CountAsync(cancellationToken);
			}
			var found = await rows
				.OrderByDescending(r => r.s.Id == currentSessionId)
				.ThenByDescending(r => r.s.Token.LocationReportTokenLatestRefreshTime > r.s.Token.LatestRefreshTime ? r.s.Token.LocationReportTokenLatestRefreshTime : r.s.Token.LatestRefreshTime)
				.ThenBy(r => r.s.Id)
				.Skip((page - 1) * PageSize).Take(PageSize)
				.Select(r => new
				{
					r.s.Id, r.DisplayName, r.s.SessionSourceId, r.s.ClientInfo.PlatformDetails, r.s.Token.CreationTime, r.s.Token.LatestRefreshTime,
					r.s.Token.LocationReportTokenLatestRefreshTime, HasKey = r.s.SessionKey != null && r.s.SessionKey != "",
				})
				.ToListAsync(cancellationToken);
			var others = Others(companyId, currentSessionId);
			return new AccountSessionPageDto
			{
				Sessions = found.Select(s => new AccountSessionDto
				{
					Id = s.Id, Name = s.DisplayName, Device = DeviceNames.Of(s.SessionSourceId, s.PlatformDetails), ClientIp = AuditLogRules.ClientIpOf(s.PlatformDetails),
					SignedInDate = s.CreationTime,
					LastUsedDate = s.LocationReportTokenLatestRefreshTime > s.LatestRefreshTime ? s.LocationReportTokenLatestRefreshTime.Value : s.LatestRefreshTime,
					IsCurrent = s.Id == currentSessionId, CanSignOut = s.HasKey && s.Id != currentSessionId,
				}).ToList(),
				Total = total,
				All = all,
				OthersToSignOut = await others.CountAsync(cancellationToken),
				OthersPeople = await others.Select(s => s.UserId).Distinct().CountAsync(cancellationToken),
				AccessTokenMinutes = jwt.Value.AccessTokenMinutes,
			};
		}

		public async Task<SignOutOutcome> SignOutAsync(int companyId, int userId, int currentSessionId, int sessionId, CancellationToken cancellationToken) =>
			(await EndAsync(companyId, userId, currentSessionId, sessionId, cancellationToken)).Outcome;

		public async Task<int?> SignOutOthersAsync(int companyId, int userId, int currentSessionId, CancellationToken cancellationToken)
		{
			var ids = await Others(companyId, currentSessionId).OrderBy(s => s.Id).Select(s => s.Id).ToListAsync(cancellationToken);
			var signedOut = 0;
			foreach (var id in ids)
			{
				// One transaction each: a failure ends the request but keeps what is done, and a repeat goes on from there.
				var (outcome, ended) = await EndAsync(companyId, userId, currentSessionId, id, cancellationToken);
				if (outcome == SignOutOutcome.SessionEnded) return null;
				if (ended) signedOut++;
			}
			return signedOut;
		}

		private Task<(SignOutOutcome Outcome, bool Ended)> EndAsync(int companyId, int userId, int currentSessionId, int sessionId, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var locked = await db.Database.SqlQuery<int>($"SELECT \"Id\" AS \"Value\" FROM user_session WHERE \"Id\" = {sessionId} AND \"CompanyId\" = {companyId} FOR UPDATE")
					.ToListAsync(cancellationToken);
				if (locked.Count == 0) return (SignOutOutcome.SessionNotFound, false);
				// An access token outlives its session: a device that was just signed out must not sign out others with it.
				if (!await Active(companyId).AnyAsync(s => s.Id == currentSessionId, cancellationToken)) return (SignOutOutcome.SessionEnded, false);
				if (sessionId == currentSessionId) return (SignOutOutcome.CurrentSession, false);

				var row = repository.GetQueryable<UserSession>(s => s.Id == sessionId && s.CompanyId == companyId).AsNoTracking();
				var session = await row.Select(s => new { s.UserId, s.StatusId, s.SessionKey, s.SessionSourceId, s.ClientInfo.PlatformDetails }).SingleAsync(cancellationToken);
				// Never call the sign-out without a key: it would end some other session that has none.
				if (string.IsNullOrEmpty(session.SessionKey)) return (SignOutOutcome.DeviceSession, false);
				if (session.StatusId != UserSessionStatus.Active) return (SignOutOutcome.Done, false);

				await auth.LogoutAsync(session.SessionKey, cancellationToken);
				if (await row.AnyAsync(s => s.StatusId == UserSessionStatus.Active, cancellationToken))
				{
					throw new InvalidOperationException($"Session {sessionId} is still active after the sign-out.");
				}

				var person = await repository.GetQueryable<User>(u => u.Id == session.UserId).AsNoTracking().Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken);
				repository.Create(new AuditLog
				{
					Date = time.GetUtcNow().UtcDateTime,
					UserId = userId,
					CompanyId = companyId,
					UserSessionId = currentSessionId,
					AuditActionTypeId = AuditActionTypeSeed.SessionSignedOut,
					Summary = DeviceNames.Cut($"Signed out {person} ({DeviceNames.Of(session.SessionSourceId, session.PlatformDetails)})", AuditLogsConstants.SummaryMax),
					Details = JsonSerializer.Serialize(new { userId = session.UserId }),
				});
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				return (SignOutOutcome.Done, true);
			});
		}
	}
}
