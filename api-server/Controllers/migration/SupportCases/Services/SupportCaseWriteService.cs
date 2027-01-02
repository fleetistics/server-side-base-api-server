using db_model.Notifications;
using api_server.Notifications;
using db_model.AiAssistance;
using db_model.Companies;
using db_model.SupportCases;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SupportCases
{
	public enum SupportCaseOutcome
	{
		Done,
		CaseNotFound,
		/// <summary>A field cannot be accepted; see Errors.</summary>
		Invalid,
		CaseClosed,
		CaseChanged,
	}

	public sealed record SupportCaseResult(SupportCaseOutcome Outcome, int Number = 0, SupportCaseMessageDto? Message = null,
		IDictionary<string, string[]>? Errors = null, short? CurrentStatusId = null, string? ChangedBy = null);

	/// <summary>
	/// The customer's writes. A write to a case locks its row first and judges the status it then has. Titles, descriptions, messages and contact details are
	/// never logged.
	/// </summary>
	public interface ISupportCaseWriteService
	{
		/// <summary>Number of the new case, or of the case already made with this key.</summary>
		Task<SupportCaseResult> CreateAsync(int companyId, int userId, SupportCaseCreateDto request, CancellationToken cancellationToken, string? portalUrl = null);
		/// <summary>For both sides; fromSupport is set by the calling endpoint, never by the request.</summary>
		Task<SupportCaseResult> AddMessageAsync(int companyId, int userId, int number, SupportCaseMessageCreateDto request, bool fromSupport, CancellationToken cancellationToken);
		Task<SupportCaseResult> CloseAsync(int companyId, int userId, int number, SupportCaseStatusDto request, CancellationToken cancellationToken);
		Task<SupportCaseResult> ReopenAsync(int companyId, int userId, int number, SupportCaseStatusDto request, CancellationToken cancellationToken);
	}

	public sealed class SupportCaseWriteService : ISupportCaseWriteService
	{
		/// <summary>The one lock under which case numbers are given.</summary>
		private const int NumberLockClass = 0x53435345; // "SCSE"

		public SupportCaseWriteService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		public async Task<SupportCaseResult> CreateAsync(int companyId, int userId, SupportCaseCreateDto request, CancellationToken cancellationToken, string? portalUrl = null)
		{
			var errors = new Dictionary<string, string[]>();
			var title = Required(errors, "Title", request.Title, SupportCaseLimits.Title, "Enter a title.");
			var contact = Required(errors, "ContactName", request.ContactName, SupportCaseLimits.Name, "Enter a contact name.");
			var email = Required(errors, "Email", request.Email, SupportCaseLimits.Email, "Enter an email address.");
			var cc = Optional(errors, "CcEmail", request.CcEmail, SupportCaseLimits.Email);
			var phone = Required(errors, "Phone", request.Phone, SupportCaseLimits.Phone, "Enter a phone number.");
			var zone = Required(errors, "TimeZone", request.TimeZone, SupportCaseLimits.TimeZone, "Select a time zone.");
			var remark = Optional(errors, "Remark", request.Remark, SupportCaseLimits.Remark);
			var description = Optional(errors, "Description", request.Description, SupportCaseLimits.Description);
			if (email.Length > 0 && !IsEmail(email)) errors.TryAdd("Email", ["Enter a valid email address."]);
			if (cc != null && !IsEmail(cc)) errors.TryAdd("CcEmail", ["Enter a valid email address."]);
			if (zone.Length > 0 && !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _)) errors.TryAdd("TimeZone", ["Select a time zone."]);
			if (request.BestTimeId is not (>= 1 and <= SupportCaseBestTime.Max)) errors.TryAdd("BestTimeId", ["Select the best time to call."]);
			if (request.CategoryId is not (>= 1 and <= SupportCaseCategory.Max)) errors.TryAdd("CategoryId", ["Select an issue type."]);
			if (request.RequestKey == Guid.Empty) errors.TryAdd("RequestKey", ["A request key is required."]);
			// A reminder that is off and has no text is not stored.
			var wanted = request.Reminder is { } asked && (asked.IsOn || !string.IsNullOrWhiteSpace(asked.Subject) || !string.IsNullOrWhiteSpace(asked.Text)) ? asked : null;
			var reminder = wanted == null ? default : CaseReminderStore.Read(wanted, errors, "Reminder.");
			if (wanted is { IsOn: true } && portalUrl == null) errors.TryAdd("Reminder.IsOn", [CaseReminderStore.NoPortal]);
			if (errors.Count > 0) return new(SupportCaseOutcome.Invalid, Errors: errors);

			var db = mRepository.DbContext;
			return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({NumberLockClass}, 0)", cancellationToken);
				var stored = await mRepository.GetQueryable<SupportCase>(c => c.CompanyId == companyId && c.RequestKey == request.RequestKey).AsNoTracking()
					.Select(c => c.Number).FirstOrDefaultAsync(cancellationToken);
				if (stored != 0) return new SupportCaseResult(SupportCaseOutcome.Done, stored);

				var highest = await mRepository.GetQueryable<SupportCase>().MaxAsync(c => (int?)c.Number, cancellationToken);
				var now = mTime.GetUtcNow().UtcDateTime;
				var item = new SupportCase
				{
					Number = Math.Max(highest + 1 ?? SupportCaseLimits.FirstNumber, SupportCaseLimits.FirstNumber), CompanyId = companyId, CreatedByUserId = userId,
					ContactName = contact, Email = email, CcEmail = cc, Phone = phone, BestTimeId = request.BestTimeId!.Value, TimeZone = zone, Remark = remark,
					Title = title, Description = description, CategoryId = request.CategoryId!.Value, PriorityId = SupportCasePriority.Medium,
					StatusId = SupportCaseStatus.Open, RequestKey = request.RequestKey, CreationDate = now, LastActivityDate = now,
				};
				mRepository.Create(item);
				await mRepository.SaveAsync(cancellationToken);
				mRepository.Create(new SupportCaseChange { CaseId = item.Id, KindId = SupportCaseChangeKind.Created, ChangedByUserId = userId, CreationDate = now });
				if (request.AiBartEntryId is { } entryId)
				{
					var entry = await mRepository.GetQueryable<AiBartEntry>(e => e.Id == entryId && e.UserId == userId && e.CompanyId == companyId && e.SupportCaseId == null)
						.AsTracking().SingleOrDefaultAsync(cancellationToken);
					if (entry != null) entry.SupportCaseId = item.Id;
				}
				if (wanted != null)
				{
					mRepository.Create(new SupportCaseReminder
					{
						CaseId = item.Id, IsOn = reminder.IsOn, EveryDays = reminder.EveryDays, Subject = reminder.Subject, Text = reminder.Text, PortalUrl = portalUrl,
						ChangedDate = now, ChangedByUserId = userId,
					});
				}
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				return new SupportCaseResult(SupportCaseOutcome.Done, item.Number);
			});
		}

		public async Task<SupportCaseResult> AddMessageAsync(int companyId, int userId, int number, SupportCaseMessageCreateDto request, bool fromSupport,
			CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var body = Required(errors, "Body", request.Body, SupportCaseLimits.Body, "Enter a message.");
			if (request.RequestKey == Guid.Empty) errors.TryAdd("RequestKey", ["A request key is required."]);
			if (errors.Count > 0) return new(SupportCaseOutcome.Invalid, Errors: errors);

			return await OnLockedAsync(companyId, number, async item =>
			{
				var message = await mRepository.GetQueryable<SupportCaseMessage>(m => m.CaseId == item.Id && m.RequestKey == request.RequestKey).AsNoTracking()
					.FirstOrDefaultAsync(cancellationToken);
				// The same key again is the stored message, also when the case was closed since.
				if (message == null)
				{
					if (item.StatusId == SupportCaseStatus.Closed) return new(SupportCaseOutcome.CaseClosed);
					var now = mTime.GetUtcNow().UtcDateTime;
					message = new SupportCaseMessage { CaseId = item.Id, Body = body, IsFromSupport = fromSupport, CreatedByUserId = userId, RequestKey = request.RequestKey, CreationDate = now };
					mRepository.Create(message);
					item.LastActivityDate = now;
					await mRepository.SaveAsync(cancellationToken);
				}
				var author = await mRepository.GetQueryable<User>(u => u.Id == message.CreatedByUserId).AsNoTracking().Select(u => u.DisplayName)
					.FirstOrDefaultAsync(cancellationToken);
				return new(SupportCaseOutcome.Done, number, new SupportCaseMessageDto
				{
					Id = message.Id, Body = message.Body, IsFromSupport = message.IsFromSupport, Author = message.IsFromSupport ? null : author, CreationDate = message.CreationDate,
				});
			}, cancellationToken);
		}

		public Task<SupportCaseResult> CloseAsync(int companyId, int userId, int number, SupportCaseStatusDto request, CancellationToken cancellationToken) =>
			ChangeStatusAsync(companyId, userId, number, request.SeenStatusId, SupportCaseStatus.Closed, null, cancellationToken);

		public async Task<SupportCaseResult> ReopenAsync(int companyId, int userId, int number, SupportCaseStatusDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var reason = Required(errors, "Reason", request.Reason, SupportCaseLimits.Reason, "Enter a reason.");
			if (errors.Count > 0) return new(SupportCaseOutcome.Invalid, Errors: errors);
			return await ChangeStatusAsync(companyId, userId, number, request.SeenStatusId, SupportCaseStatus.Open, reason, cancellationToken);
		}

		/// <summary>Close (reason null) or reopen.</summary>
		private Task<SupportCaseResult> ChangeStatusAsync(int companyId, int userId, int number, short seen, short to, string? reason, CancellationToken cancellationToken) =>
			OnLockedAsync(companyId, number, async item =>
			{
				var last = await mRepository.GetQueryable<SupportCaseChange>(c => c.CaseId == item.Id && c.KindId == SupportCaseChangeKind.Status).AsNoTracking()
					.OrderByDescending(c => c.Id).FirstOrDefaultAsync(cancellationToken);
				// The same action of the same user again, for example after a lost answer.
				if (item.StatusId == to && last != null && last.ChangedByUserId == userId && last.ToId == to && last.FromId == seen) return new(SupportCaseOutcome.Done, number);

				var allowed = to == SupportCaseStatus.Closed
					? item.StatusId != SupportCaseStatus.Closed
					: item.StatusId is SupportCaseStatus.Resolved or SupportCaseStatus.Closed;
				if (item.StatusId != seen || !allowed)
				{
					// A name is given only for someone of the company.
					var members = mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId);
					var by = last == null ? null : await mRepository.GetQueryable<User>(u => u.Id == last.ChangedByUserId && members.Any(m => m.UserId == u.Id))
						.AsNoTracking().Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken);
					return new(SupportCaseOutcome.CaseChanged, CurrentStatusId: item.StatusId, ChangedBy: by ?? (last == null ? null : "Support"));
				}

				var now = mTime.GetUtcNow().UtcDateTime;
				mRepository.Create(new SupportCaseChange
				{
					CaseId = item.Id, KindId = SupportCaseChangeKind.Status, FromId = item.StatusId, ToId = to, Reason = reason, ChangedByUserId = userId, CreationDate = now,
				});
				item.StatusId = to;
				item.LastActivityDate = now;
				await mRepository.SaveAsync(cancellationToken);
				return new(SupportCaseOutcome.Done, number);
			}, cancellationToken);

		/// <summary>Runs a write with the company's case row locked until the end.</summary>
		private async Task<SupportCaseResult> OnLockedAsync(int companyId, int number, Func<SupportCase, Task<SupportCaseResult>> write, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var locked = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM support_case WHERE "Number" = {number} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return new SupportCaseResult(SupportCaseOutcome.CaseNotFound);
				var id = locked[0];
				var item = await mRepository.GetQueryable<SupportCase>(c => c.Id == id).SingleAsync(cancellationToken);
				var result = await write(item);
				await transaction.CommitAsync(cancellationToken);
				return result;
			});
		}

		private static string Required(Dictionary<string, string[]> errors, string field, string? value, int max, string missing)
		{
			var text = Optional(errors, field, value, max);
			if (text == null) errors.TryAdd(field, [missing]);
			return text ?? "";
		}

		private static string? Optional(Dictionary<string, string[]> errors, string field, string? value, int max)
		{
			var text = value?.Trim();
			if (string.IsNullOrEmpty(text)) return null;
			// PostgreSQL stores no null character.
			text = text.Replace("\0", "");
			if (text.Length > max) errors.TryAdd(field, [$"At most {max} characters."]);
			return text.Length == 0 ? null : text;
		}

		private static bool IsEmail(string text)
		{
			var at = text.IndexOf('@');
			return at > 0 && at == text.LastIndexOf('@') && at < text.Length - 1 && !text.Any(char.IsWhiteSpace);
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
