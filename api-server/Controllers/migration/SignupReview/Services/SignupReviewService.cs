using db_model.AccountManagement;
using api_server.AccountManagement;
using System.Text.Json;
using api_server.AccountAccess;
using api_server.Auth;
using api_server.Inventory;
using db_model.AuditLogs;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.SignupReview;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace api_server.SignupReview
{
	public enum SignupOutcome { Done, Invalid, SessionEnded, SignupNotFound, OwnAccount, OperatorUser, StatusChanged, UserNameTaken }

	public sealed record SignupResult<T>(SignupOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null, string? Message = null)
	{
		public static SignupResult<T> Ok(T value) => new(SignupOutcome.Done, value);
		public static SignupResult<T> Fail(SignupOutcome outcome, string? message = null) => new(outcome, Message: message);
		public static SignupResult<T> Invalid(string field, string message) => new(SignupOutcome.Invalid, Errors: new() { [field] = [message] });
	}

	public sealed record SignupCaller(int UserId, int CompanyId, int SessionId);

	public interface ISignupReviewService
	{
		Task<SignupResult<SignupListDto>> ListAsync(int callerId, SignupQuery query, CancellationToken cancellationToken);
		Task<SignupResult<SignupDetailDto>> GetAsync(int callerId, int userId, int callerCompanyId, CancellationToken cancellationToken);
		Task<SignupResult<SignupDetailDto>> ApproveAsync(SignupCaller caller, int userId, bool allowPurchaseOrders, CancellationToken cancellationToken);
		Task<SignupResult<SignupDetailDto>> BlockAsync(SignupCaller caller, int userId, string? reason, CancellationToken cancellationToken);
		Task<SignupResult<SignupDetailDto>> EndSessionsAsync(SignupCaller caller, int userId, CancellationToken cancellationToken);
		Task<SignupResult<SignupDetailDto>> UnblockAsync(SignupCaller caller, int userId, CancellationToken cancellationToken);
		Task<SignupResult<SignupDetailDto>> AddNoteAsync(SignupCaller caller, int userId, string? text, CancellationToken cancellationToken);
		Task<SignupSettingsDto> SettingsAsync(CancellationToken cancellationToken);
		Task<SignupResult<SignupSettingsDto>> AddDomainAsync(SignupCaller caller, string? domain, CancellationToken cancellationToken);
		Task<SignupResult<SignupSettingsDto>> RemoveDomainAsync(SignupCaller caller, string? domain, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The registrations in the portal after the start row, and the decisions about them. A decision locks the person's user row, as an entry may have no review row yet, and reads the
	/// state again. Sessions end through <see cref="AuthService.LogoutAsync"/>. Neither log lines nor audit texts hold an email, phone, reason or note.
	/// </summary>
	public sealed class SignupReviewService(IRepository repository, AuthService auth, IOptions<JwtOptions> jwt, TimeProvider time, ILogger<SignupReviewService> logger) : ISignupReviewService
	{
		private const int PageSize = 25;
		private static readonly string[] EventNames = ["approved", "blocked", "unblocked", "note", "sessions-ended"];
		private static readonly string[] StatusNames = ["pending", "approved", "blocked"];

		private sealed record Entry(int Id, string Name, string? Email, string? Phone, short UserStatusId, int CompanyId, short ReviewStatusId);
		private sealed record Membership(int UserId, string Company, bool IsOperator);

		// ---------------------------------------------------------------- reads

		/// <summary>Who is an entry: registered in the portal after the start, activated, and either still active or decided here.</summary>
		private IQueryable<User> EntryUsers(int lastUserId)
		{
			var reviews = repository.GetQueryable<SignupReviewEntry>();
			return repository.GetQueryable<User>(u => u.UserSourceId == UserSource.Registration_Portal && u.Id > lastUserId && u.StatusId != UserStatus.JustCreated
				&& (u.StatusId == UserStatus.Active || reviews.Any(r => r.UserId == u.Id))).AsNoTracking();
		}

		private async Task<SignupReviewStart?> StartAsync(CancellationToken cancellationToken) =>
			await repository.GetQueryable<SignupReviewStart>(s => s.Id == SignupReviewStart.RowId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);

		private async Task<List<Entry>> EntriesAsync(SignupReviewStart? start, CancellationToken cancellationToken)
		{
			// Without the start row nothing is listed.
			if (start == null) return [];
			var rows = await (from u in EntryUsers(start.LastUserId)
							  join r0 in repository.GetQueryable<SignupReviewEntry>().AsNoTracking() on u.Id equals r0.UserId into reviews
							  from r in reviews.DefaultIfEmpty()
							  select new { u.Id, u.DisplayName, u.Email, u.Phone, u.StatusId, u.CompanyId, ReviewStatusId = (short?)r.StatusId }).ToListAsync(cancellationToken);
			return rows.Select(r => new Entry(r.Id, r.DisplayName, r.Email, r.Phone, r.StatusId, r.CompanyId, r.ReviewStatusId ?? SignupReviewStatus.Pending)).ToList();
		}

		private async Task<ILookup<int, Membership>> MembershipsAsync(IQueryable<int> userIds, CancellationToken cancellationToken)
		{
			var rows = await (from m in repository.GetQueryable<User2Company>(m => m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany).AsNoTracking()
							  join c in repository.GetQueryable<Company>().AsNoTracking() on m.CompanyId equals c.Id
							  where userIds.Contains(m.UserId)
							  orderby c.Name
							  select new { m.UserId, c.Name, c.PermissionLevelId }).ToListAsync(cancellationToken);
			return rows.ToLookup(r => r.UserId, r => new Membership(r.UserId, r.Name ?? "", r.PermissionLevelId == CompanyPermissionLevel.SiteOwner));
		}

		private async Task<HashSet<int>> OperatorCompaniesAsync(CancellationToken cancellationToken) =>
			(await repository.GetQueryable<Company>(c => c.PermissionLevelId == CompanyPermissionLevel.SiteOwner).AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken)).ToHashSet();

		private async Task<List<string>> DomainsAsync(CancellationToken cancellationToken) =>
			await repository.GetQueryable<SignupCompetitorDomain>().AsNoTracking().OrderBy(d => d.Domain).Select(d => d.Domain).ToListAsync(cancellationToken);

		/// <summary>The flags of each entry; a duplicate phone is one held by another entry.</summary>
		private static Dictionary<int, List<string>> Flags(List<Entry> entries, List<string> competitors)
		{
			var phones = entries.Select(e => SignupRules.PhoneKey(e.Phone)).OfType<string>().GroupBy(p => p).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
			return entries.ToDictionary(e => e.Id, e =>
			{
				var flags = new List<string>();
				if (SignupRules.EmailDomain(e.Email) is { } domain)
				{
					if (competitors.Any(c => SignupRules.Matches(domain, c))) flags.Add(SignupRules.Competitor);
					if (SignupRules.FreeEmailDomains.Contains(domain)) flags.Add(SignupRules.FreeEmail);
				}
				if (SignupRules.PhoneKey(e.Phone) is { } phone && phones.Contains(phone)) flags.Add(SignupRules.DuplicatePhone);
				return flags;
			});
		}

		private static bool IsOperator(Entry e, HashSet<int> operatorCompanies, ILookup<int, Membership> memberships) =>
			operatorCompanies.Contains(e.CompanyId) || memberships[e.Id].Any(m => m.IsOperator);

		private static SignupRowDto Row(Entry e, int callerId, bool isOperator, IEnumerable<Membership> memberships, List<string> flags, DateTime? firstSignIn) => new()
		{
			UserId = e.Id, Name = e.Name, EmailDomain = SignupRules.EmailDomain(e.Email), Phone = e.Phone, Companies = memberships.Select(m => m.Company).Distinct().ToList(), FirstSignIn = firstSignIn,
			Flags = flags, Status = StatusNames[e.ReviewStatusId], ChangedElsewhere = e.ReviewStatusId == SignupReviewStatus.Blocked && e.UserStatusId != UserStatus.Suspended,
			CanApprove = e.ReviewStatusId == SignupReviewStatus.Pending, CanBlock = e.UserStatusId == UserStatus.Active && e.Id != callerId && !isOperator,
			CanUnblock = e.ReviewStatusId == SignupReviewStatus.Blocked && e.UserStatusId == UserStatus.Suspended,
		};

		private async Task<Dictionary<int, DateTime?>> FirstSignInsAsync(List<int> userIds, CancellationToken cancellationToken)
		{
			if (userIds.Count == 0) return [];
			var rows = await repository.GetQueryable<UserSession>(s => userIds.Contains(s.UserId)).AsNoTracking()
				.GroupBy(s => s.UserId).Select(g => new { g.Key, First = g.Min(s => (DateTime?)s.Token.CreationTime) }).ToListAsync(cancellationToken);
			return rows.ToDictionary(r => r.Key, r => Utc(r.First));
		}

		public async Task<SignupResult<SignupListDto>> ListAsync(int callerId, SignupQuery query, CancellationToken cancellationToken)
		{
			var status = string.IsNullOrEmpty(query.Status) ? "open" : query.Status;
			if (status is not ("open" or "flagged" or "approved" or "blocked" or "all")) return SignupResult<SignupListDto>.Invalid("Status", "Status must be open, flagged, approved, blocked or all.");
			if (query.Page is < 1 or > 10000) return SignupResult<SignupListDto>.Invalid("Page", "Page must be between 1 and 10000.");

			var start = await StartAsync(cancellationToken);
			var entries = await EntriesAsync(start, cancellationToken);
			var memberships = start == null ? Enumerable.Empty<Membership>().ToLookup(m => m.UserId)
				: await MembershipsAsync(EntryUsers(start.LastUserId).Select(u => u.Id), cancellationToken);
			var operators = await OperatorCompaniesAsync(cancellationToken);
			var flags = Flags(entries, await DomainsAsync(cancellationToken));

			// The Flagged figure and the list of that status.
			bool IsFlagged(Entry e) => e.ReviewStatusId == SignupReviewStatus.Pending && flags[e.Id].Count > 0;
			IEnumerable<Entry> matching = status switch
			{
				"flagged" => entries.Where(IsFlagged),
				"open" => entries.Where(e => e.ReviewStatusId == SignupReviewStatus.Pending),
				"approved" => entries.Where(e => e.ReviewStatusId == SignupReviewStatus.Approved),
				"blocked" => entries.Where(e => e.ReviewStatusId == SignupReviewStatus.Blocked),
				_ => entries,
			};
			var term = query.Search?.Trim();
			if (!string.IsNullOrEmpty(term))
			{
				bool Has(string? value) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
				matching = matching.Where(e => Has(e.Name) || Has(e.Email) || Has(e.Phone) || memberships[e.Id].Any(m => Has(m.Company)));
			}
			var found = matching.OrderByDescending(e => e.Id).ToList();
			var page = found.Skip((query.Page - 1) * PageSize).Take(PageSize).ToList();
			var first = await FirstSignInsAsync(page.Select(e => e.Id).ToList(), cancellationToken);
			return SignupResult<SignupListDto>.Ok(new SignupListDto
			{
				Items = page.Select(e => Row(e, callerId, IsOperator(e, operators, memberships), memberships[e.Id], flags[e.Id], first.GetValueOrDefault(e.Id))).ToList(),
				TotalMatching = found.Count, PageSize = PageSize, Total = entries.Count,
				Awaiting = entries.Count(e => e.ReviewStatusId == SignupReviewStatus.Pending),
				Flagged = entries.Count(IsFlagged),
				Approved = entries.Count(e => e.ReviewStatusId == SignupReviewStatus.Approved),
				Blocked = entries.Count(e => e.ReviewStatusId == SignupReviewStatus.Blocked),
				StartDate = Utc(start?.StartDate), AccessTokenMinutes = jwt.Value.AccessTokenMinutes,
			});
		}

		// The same rule as "Active sessions": a session that simply ran out can still have the status Active.
		private IQueryable<UserSession> OpenSessions(int userId)
		{
			var now = time.GetUtcNow().UtcDateTime;
			return repository.GetQueryable<UserSession>(s => s.UserId == userId && s.StatusId == UserSessionStatus.Active && s.Token.ExpirationTime > now).AsNoTracking();
		}

		public async Task<SignupResult<SignupDetailDto>> GetAsync(int callerId, int userId, int callerCompanyId, CancellationToken cancellationToken)
		{
			var start = await StartAsync(cancellationToken);
			// The flags compare against every entry, so all are read.
			var entries = await EntriesAsync(start, cancellationToken);
			var entry = entries.FirstOrDefault(e => e.Id == userId);
			if (entry == null) return SignupResult<SignupDetailDto>.Fail(SignupOutcome.SignupNotFound);
			var memberships = await MembershipsAsync(repository.GetQueryable<User>(u => u.Id == userId).Select(u => u.Id), cancellationToken);
			var flags = Flags(entries, await DomainsAsync(cancellationToken))[userId];
			var isOperator = IsOperator(entry, await OperatorCompaniesAsync(cancellationToken), memberships);
			var review = await repository.GetQueryable<SignupReviewEntry>(r => r.UserId == userId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var events = await repository.GetQueryable<SignupReviewEvent>(e => e.UserId == userId).AsNoTracking().OrderByDescending(e => e.Id).ToListAsync(cancellationToken);
			var byIds = events.Select(e => e.ByUserId).Append(review?.DecidedByUserId ?? 0).Distinct().ToList();
			var names = await repository.GetQueryable<User>(u => byIds.Contains(u.Id)).AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
			var open = await OpenSessions(userId).CountAsync(cancellationToken);
			var unendable = await OpenSessions(userId).CountAsync(s => s.SessionKey == null || s.SessionKey == "", cancellationToken);
			var row = Row(entry, callerId, isOperator, memberships[userId], flags, (await FirstSignInsAsync([userId], cancellationToken)).GetValueOrDefault(userId));
			// Only a company already in the caller's book can be allowed purchase orders here; approving adds no company to it.
			var signupCompany = await repository.GetQueryable<User>(u => u.Id == userId).AsNoTracking().Select(u => u.CompanyId).FirstOrDefaultAsync(cancellationToken);
			var canAllow = await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == callerCompanyId && a.CompanyId == signupCompany && !a.PurchaseOrdersAllowed).AnyAsync(cancellationToken);
			return SignupResult<SignupDetailDto>.Ok(new SignupDetailDto
			{
				CanAllowPurchaseOrders = canAllow,
				Entry = row, Email = entry.Email, Reason = review?.Reason,
				DecidedByName = review?.DecidedByUserId is { } by ? names.GetValueOrDefault(by) : null, DecidedAt = Utc(review?.DecidedAt),
				History = events.Select(e => new SignupEventDto { Kind = EventNames[e.KindId - 1], Text = e.Text, ByName = names.GetValueOrDefault(e.ByUserId) ?? "", At = Utc(e.CreationDate) }).ToList(),
				OpenSessions = open, UnendableSessions = unendable, CanEndSessions = row.CanUnblock && open > unendable, AccessTokenMinutes = jwt.Value.AccessTokenMinutes,
			});
		}

		// ---------------------------------------------------------------- decisions

		/// <summary>The person of a decision, read under the lock of their user row.</summary>
		private sealed record Person(int Id, string Name, string UserName, short StatusId, int CompanyId, SignupReviewEntry? Review)
		{
			public short ReviewStatusId => Review?.StatusId ?? SignupReviewStatus.Pending;
		}

		/// <summary>One transaction: the caller's session, the lock of the user row, the entry, then the work; committed when it is done.</summary>
		private async Task<SignupResult<SignupDetailDto>> DecideAsync(SignupCaller caller, int userId, Func<Person, Task<SignupResult<SignupDetailDto>?>> work, CancellationToken cancellationToken)
		{
			SignupResult<SignupDetailDto>? refused;
			try
			{
				refused = await StockTransactions.RunAsync<SignupResult<SignupDetailDto>?>(repository, async () =>
				{
					// An access token outlives its session: a device that was just signed out must not decide with it.
					if (!await CallerActiveAsync(caller, cancellationToken)) return (SignupResult<SignupDetailDto>.Fail(SignupOutcome.SessionEnded), false);
					await repository.DbContext.Database.SqlQuery<int>($"SELECT \"Id\" AS \"Value\" FROM \"user\" WHERE \"Id\" = {userId} FOR UPDATE").ToListAsync(cancellationToken);
					var start = await StartAsync(cancellationToken);
					var user = start == null ? null : await EntryUsers(start.LastUserId).Where(u => u.Id == userId)
						.Select(u => new { u.DisplayName, u.UserName, u.StatusId, u.CompanyId }).FirstOrDefaultAsync(cancellationToken);
					if (user == null) return (SignupResult<SignupDetailDto>.Fail(SignupOutcome.SignupNotFound), false);
					var review = await repository.GetQueryable<SignupReviewEntry>(r => r.UserId == userId).FirstOrDefaultAsync(cancellationToken);
					var result = await work(new Person(userId, user.DisplayName, user.UserName, user.StatusId, user.CompanyId, review));
					return (result, result == null);
				}, cancellationToken);
			}
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return refused ?? await GetAsync(caller.UserId, userId, caller.CompanyId, cancellationToken);
		}

		private Task<bool> CallerActiveAsync(SignupCaller caller, CancellationToken cancellationToken)
		{
			var now = time.GetUtcNow().UtcDateTime;
			return repository.GetQueryable<UserSession>(s => s.Id == caller.SessionId && s.CompanyId == caller.CompanyId && s.StatusId == UserSessionStatus.Active && s.Token.ExpirationTime > now)
				.AnyAsync(cancellationToken);
		}

		private static SignupResult<SignupDetailDto> Changed(Person p) => SignupResult<SignupDetailDto>.Fail(SignupOutcome.StatusChanged,
			p.ReviewStatusId switch
			{
				SignupReviewStatus.Approved => "Somebody changed this entry: it is approved now.",
				SignupReviewStatus.Blocked => "Somebody changed this entry: it is blocked now.",
				_ => "Somebody changed this entry: it is awaiting review now.",
			});

		private SignupReviewEntry ReviewOf(Person p)
		{
			if (p.Review != null) return p.Review;
			var review = new SignupReviewEntry { UserId = p.Id, StatusId = SignupReviewStatus.Pending };
			repository.Create(review);
			return review;
		}

		private void AddEvent(SignupCaller caller, int userId, short kind, string? text) =>
			repository.Create(new SignupReviewEvent { UserId = userId, KindId = kind, Text = text, ByUserId = caller.UserId, CreationDate = time.GetUtcNow().UtcDateTime });

		/// <summary>The person by name; a name typed as an address is not repeated.</summary>
		private static string Named(Person p) => string.IsNullOrWhiteSpace(p.Name) || p.Name.Contains('@') ? $"user {p.Id}" : p.Name;

		private void Audit(SignupCaller caller, short actionType, string summary, object details) => repository.Create(new AuditLog
		{
			Date = time.GetUtcNow().UtcDateTime, UserId = caller.UserId, CompanyId = caller.CompanyId, UserSessionId = caller.SessionId, AuditActionTypeId = actionType,
			Summary = DeviceNames.Cut(summary, AuditLogsConstants.SummaryMax), Details = JsonSerializer.Serialize(details),
		});

		/// <summary>Ends every session of the person that is Active and has a key. A sign-out without a key would end somebody else's session, so it is never called.</summary>
		private async Task<int> EndAllAsync(int userId, CancellationToken cancellationToken)
		{
			var keys = await repository.GetQueryable<UserSession>(s => s.UserId == userId && s.StatusId == UserSessionStatus.Active && s.SessionKey != null && s.SessionKey != "")
				.AsNoTracking().OrderBy(s => s.Id).Select(s => s.SessionKey).ToListAsync(cancellationToken);
			foreach (var key in keys) await auth.LogoutAsync(key!, cancellationToken);
			return keys.Count;
		}

		public Task<SignupResult<SignupDetailDto>> ApproveAsync(SignupCaller caller, int userId, bool allowPurchaseOrders, CancellationToken cancellationToken) =>
			DecideAsync(caller, userId, async p =>
			{
				if (p.ReviewStatusId != SignupReviewStatus.Pending) return Changed(p);
				var review = ReviewOf(p);
				review.StatusId = SignupReviewStatus.Approved;
				review.DecidedByUserId = caller.UserId;
				review.DecidedAt = time.GetUtcNow().UtcDateTime;
				AddEvent(caller, userId, SignupReviewEventKind.Approved, null);
				Audit(caller, AuditActionTypeSeed.SignupApproved, $"Approved the signup of {Named(p)}", new { userId });
				if (allowPurchaseOrders)
				{
					var account = await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == caller.CompanyId && a.CompanyId == p.CompanyId).SingleOrDefaultAsync(cancellationToken);
					if (account == null) return SignupResult<SignupDetailDto>.Invalid("AllowPurchaseOrders", "This company is not in your account list.");
					var now = time.GetUtcNow().UtcDateTime;
					if (await PaymentSettings.SetPurchaseOrdersAsync(repository, account, true, caller.UserId, now, cancellationToken))
						Audit(caller, AuditActionTypeSeed.AccountPaymentSettingsChanged, "Allowed purchase orders for the company of an approved signup", new Dictionary<string, string> { ["purchase orders"] = "Off to On" });
				}
				await repository.SaveAsync(cancellationToken);
				return null;
			}, cancellationToken);

		public async Task<SignupResult<SignupDetailDto>> BlockAsync(SignupCaller caller, int userId, string? reason, CancellationToken cancellationToken)
		{
			var text = reason?.Trim();
			if (string.IsNullOrEmpty(text) || text.Length > SignupReviewLimits.Reason) return SignupResult<SignupDetailDto>.Invalid("Reason", $"Enter a reason of at most {SignupReviewLimits.Reason} characters.");
			var blocked = false;
			var result = await DecideAsync(caller, userId, async p =>
			{
				if (userId == caller.UserId) return SignupResult<SignupDetailDto>.Fail(SignupOutcome.OwnAccount);
				var operators = await OperatorCompaniesAsync(cancellationToken);
				var memberships = await MembershipsAsync(repository.GetQueryable<User>(u => u.Id == userId).Select(u => u.Id), cancellationToken);
				if (operators.Contains(p.CompanyId) || memberships[userId].Any(m => m.IsOperator)) return SignupResult<SignupDetailDto>.Fail(SignupOutcome.OperatorUser);
				// Also an entry that is blocked here while the account was made active elsewhere, so nobody is stuck.
				if (p.StatusId != UserStatus.Active)
				{
					return p.ReviewStatusId == SignupReviewStatus.Blocked ? Changed(p) : SignupResult<SignupDetailDto>.Fail(SignupOutcome.StatusChanged);
				}

				var review = ReviewOf(p);
				review.StatusId = SignupReviewStatus.Blocked;
				review.PreviousUserStatusId = p.StatusId;
				review.Reason = text;
				review.DecidedByUserId = caller.UserId;
				review.DecidedAt = time.GetUtcNow().UtcDateTime;
				await repository.GetQueryable<User>(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusId, UserStatus.Suspended), cancellationToken);
				AddEvent(caller, userId, SignupReviewEventKind.Blocked, text);
				Audit(caller, AuditActionTypeSeed.SignupBlocked, $"Blocked the signup of {Named(p)}", new { userId });
				await repository.SaveAsync(cancellationToken);
				await EndAllAsync(userId, cancellationToken);
				blocked = true;
				return null;
			}, cancellationToken);
			if (!blocked || result.Outcome != SignupOutcome.Done) return result;
			// A sign-in at the same instant may have made a session after the list above: look once more. A failure leaves the block in place and the answer shows the open session.
			try
			{
				if (await EndAllAsync(userId, cancellationToken) == 0) return result;
			}
			catch (Exception e) when (e is not OperationCanceledException)
			{
				logger.LogWarning("Could not end a new session of blocked user {UserId}: {Error}", userId, e.GetType().Name);
			}
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return await GetAsync(caller.UserId, userId, caller.CompanyId, cancellationToken);
		}

		public Task<SignupResult<SignupDetailDto>> EndSessionsAsync(SignupCaller caller, int userId, CancellationToken cancellationToken) =>
			DecideAsync(caller, userId, async p =>
			{
				if (p.ReviewStatusId != SignupReviewStatus.Blocked) return Changed(p);
				if (p.StatusId != UserStatus.Suspended) return SignupResult<SignupDetailDto>.Fail(SignupOutcome.StatusChanged);
				if (await EndAllAsync(userId, cancellationToken) == 0) return null;
				AddEvent(caller, userId, SignupReviewEventKind.SessionsEnded, null);
				Audit(caller, AuditActionTypeSeed.SessionSignedOut, $"Signed out {Named(p)}", new { userId });
				await repository.SaveAsync(cancellationToken);
				return null;
			}, cancellationToken);

		public Task<SignupResult<SignupDetailDto>> UnblockAsync(SignupCaller caller, int userId, CancellationToken cancellationToken) =>
			DecideAsync(caller, userId, async p =>
			{
				if (p.ReviewStatusId != SignupReviewStatus.Blocked) return Changed(p);
				if (p.StatusId != UserStatus.Suspended) return SignupResult<SignupDetailDto>.Fail(SignupOutcome.StatusChanged);
				// Compared as the sign-in does: == on the column.
				var name = p.UserName;
				if (await repository.GetQueryable<User>(u => u.Id != userId && u.StatusId == UserStatus.Active && u.UserName == name).AnyAsync(cancellationToken))
					return SignupResult<SignupDetailDto>.Fail(SignupOutcome.UserNameTaken);
				var review = p.Review!;
				var earlier = review.PreviousUserStatusId ?? UserStatus.Active;
				await repository.GetQueryable<User>(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusId, earlier), cancellationToken);
				review.StatusId = SignupReviewStatus.Pending;
				review.PreviousUserStatusId = null;
				review.Reason = null;
				review.DecidedByUserId = null;
				review.DecidedAt = null;
				AddEvent(caller, userId, SignupReviewEventKind.Unblocked, null);
				Audit(caller, AuditActionTypeSeed.SignupUnblocked, $"Unblocked the signup of {Named(p)}", new { userId });
				await repository.SaveAsync(cancellationToken);
				return null;
			}, cancellationToken);

		public async Task<SignupResult<SignupDetailDto>> AddNoteAsync(SignupCaller caller, int userId, string? text, CancellationToken cancellationToken)
		{
			var note = text?.Trim();
			if (string.IsNullOrEmpty(note) || note.Length > SignupReviewLimits.Note) return SignupResult<SignupDetailDto>.Invalid("Text", $"Enter a note of at most {SignupReviewLimits.Note} characters.");
			return await DecideAsync(caller, userId, async _ =>
			{
				AddEvent(caller, userId, SignupReviewEventKind.Note, note);
				await repository.SaveAsync(cancellationToken);
				return null;
			}, cancellationToken);
		}

		// ---------------------------------------------------------------- settings

		public async Task<SignupSettingsDto> SettingsAsync(CancellationToken cancellationToken) => new()
		{
			Domains = await DomainsAsync(cancellationToken), FreeEmailDomains = [.. SignupRules.FreeEmailDomains], StartDate = Utc((await StartAsync(cancellationToken))?.StartDate),
		};

		public Task<SignupResult<SignupSettingsDto>> AddDomainAsync(SignupCaller caller, string? domain, CancellationToken cancellationToken) =>
			ChangeDomainAsync(caller, domain, async value =>
			{
				if (await repository.GetQueryable<SignupCompetitorDomain>(d => d.Domain == value).AnyAsync(cancellationToken)) return false;
				repository.Create(new SignupCompetitorDomain { Domain = value, CreatedByUserId = caller.UserId, CreationDate = time.GetUtcNow().UtcDateTime });
				Audit(caller, AuditActionTypeSeed.SignupSettingsChanged, $"Added the competitor domain {value}", new { domain = value });
				await repository.SaveAsync(cancellationToken);
				return true;
			}, cancellationToken);

		public Task<SignupResult<SignupSettingsDto>> RemoveDomainAsync(SignupCaller caller, string? domain, CancellationToken cancellationToken) =>
			ChangeDomainAsync(caller, domain, async value =>
			{
				if (await repository.GetQueryable<SignupCompetitorDomain>(d => d.Domain == value).ExecuteDeleteAsync(cancellationToken) == 0) return false;
				Audit(caller, AuditActionTypeSeed.SignupSettingsChanged, $"Removed the competitor domain {value}", new { domain = value });
				await repository.SaveAsync(cancellationToken);
				return true;
			}, cancellationToken);

		/// <summary>Adding a listed domain or removing a missing one is no error and writes nothing.</summary>
		private async Task<SignupResult<SignupSettingsDto>> ChangeDomainAsync(SignupCaller caller, string? domain, Func<string, Task<bool>> change, CancellationToken cancellationToken)
		{
			if (SignupRules.Domain(domain) is not { } value) return SignupResult<SignupSettingsDto>.Invalid("Domain", "Enter a domain such as example.com.");
			try
			{
				var allowed = await StockTransactions.RunAsync<bool>(repository, async () =>
				{
					if (!await CallerActiveAsync(caller, cancellationToken)) return (false, false);
					return (true, await change(value));
				}, cancellationToken);
				if (!allowed) return SignupResult<SignupSettingsDto>.Fail(SignupOutcome.SessionEnded);
			}
			// Added by somebody else in the same instant.
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { }
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return SignupResult<SignupSettingsDto>.Ok(await SettingsAsync(cancellationToken));
		}

		private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

		private static DateTime? Utc(DateTime? value) => value is { } v ? Utc(v) : null;
	}
}
