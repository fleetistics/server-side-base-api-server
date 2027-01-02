using System.Globalization;
using api_server.CompanySettings;
using api_server.FleetManagement;
using db_model.TimeOff;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.TimeOff
{
	public enum TimeOffOutcome
	{
		Done,
		/// <summary>There is no such request in the caller's company.</summary>
		RequestNotFound,
		/// <summary>A field cannot be accepted; see Field and Message.</summary>
		Invalid,
		RequestOverlaps,
		OwnRequest,
		NotOwnRequest,
		RequestNotPending,
		RequestStarted,
	}

	public sealed record TimeOffResult(TimeOffOutcome Outcome, TimeOffRowDto? Value = null, string? Field = null, string? Message = null);

	/// <summary>Team: every request of the company, else the caller's own. When: upcoming, current or past.</summary>
	public sealed record TimeOffQuery(bool Team, string? When, short? StatusId, string? Search, string? Sort, bool Descending);

	public interface ITimeOffService
	{
		Task<TimeOffPageDto> ListAsync(int companyId, int userId, TimeOffQuery query, int page, int pageSize, CancellationToken cancellationToken);
		Task<TimeOffSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Submits a request for the person <paramref name="userId"/>.</summary>
		Task<TimeOffResult> CreateAsync(int companyId, int userId, TimeOffCreateDto request, CancellationToken cancellationToken);
		/// <summary>
		/// The same, and runs <paramref name="inTransaction"/> with the id of the new request before the commit, so another row can be saved together with it. The
		/// callback may run again when the transaction is retried. An exception from it saves nothing.
		/// </summary>
		Task<TimeOffResult> CreateAsync(int companyId, int userId, TimeOffCreateDto request, Func<int, Task> inTransaction, CancellationToken cancellationToken);
		/// <summary>Approves, or denies with a note, a pending request of another person.</summary>
		Task<TimeOffResult> DecideAsync(int companyId, int userId, int id, bool approve, string? note, CancellationToken cancellationToken);
		Task<TimeOffResult> CancelAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
	}

	/// <summary>The time off of a company. Nothing is deleted; every change of status is kept. Reasons and notes are never logged.</summary>
	public sealed class TimeOffService : ITimeOffService
	{
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		public TimeOffService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time, ILogger<TimeOffService> logger)
		{
			mAccess = access;
			mRepository = repository;
			mSettings = settings;
			mTime = time;
			mLogger = logger;
		}

		private const short Past = 1, Current = 2, Upcoming = 3;

		private sealed class Joined
		{
			public required TimeOffRequest Request { get; init; }
			public string? PersonName { get; init; }
			public string? ApproverName { get; init; }
		}

		private IQueryable<TimeOffRequest> Company(int companyId) => mRepository.GetQueryable<TimeOffRequest>(r => r.CompanyId == companyId).AsNoTracking();

		// Names come from User, not from the membership: requests of someone who left keep their name.
		private IQueryable<Joined> Join(IQueryable<TimeOffRequest> requests)
		{
			var users = mRepository.GetQueryable<User>().AsNoTracking();
			return from r in requests
				join u in users on r.UserId equals u.Id
				join a in users on r.DecidedByUserId equals (int?)a.Id into approvers
				from a in approvers.DefaultIfEmpty()
				select new Joined { Request = r, PersonName = u.DisplayName, ApproverName = a == null ? null : a.DisplayName };
		}

		private IQueryable<TimeOffRequest> Team(api_server.OrgAccess.OrgReach reach) => mAccess.People(reach, Company(reach.CompanyId), r => (int?)r.UserId);

		private IQueryable<Joined> Matching(api_server.OrgAccess.OrgReach reach, int userId, TimeOffQuery query, DateOnly today)
		{
			var requests = Team(reach);
			if (!query.Team) requests = requests.Where(r => r.UserId == userId);
			if (query.StatusId is { } status) requests = requests.Where(r => r.StatusId == status);
			requests = query.When switch
			{
				"upcoming" => requests.Where(r => r.StartDate > today),
				"current" => requests.Where(r => r.StartDate <= today && r.EndDate >= today),
				"past" => requests.Where(r => r.EndDate < today),
				_ => requests,
			};
			var rows = Join(requests);
			if (WorkOrderRules.Text(query.Search)?.ToLower() is { } term)
			{
				var types = Enumerable.Range(1, TimeOffType.Max).Select(i => (short)i).Where(i => TimeOffType.Names[i - 1].ToLower().Contains(term)).ToArray();
				// The text columns use a nondeterministic collation, which LIKE cannot work with.
				rows = rows.Where(j => ("to-" + j.Request.Number.ToString()).Contains(term)
					|| types.Contains(j.Request.TypeId)
					|| (j.PersonName != null && EF.Functions.Collate(j.PersonName, "default").ToLower().Contains(term))
					|| (j.ApproverName != null && EF.Functions.Collate(j.ApproverName, "default").ToLower().Contains(term))
					|| (j.Request.OtherType != null && EF.Functions.Collate(j.Request.OtherType, "default").ToLower().Contains(term))
					|| (j.Request.Reason != null && EF.Functions.Collate(j.Request.Reason, "default").ToLower().Contains(term)));
			}
			return rows;
		}

		private static IQueryable<Joined> Sort(IQueryable<Joined> rows, string? sort, bool descending, DateOnly today)
		{
			IOrderedQueryable<Joined>? ordered = sort switch
			{
				"request" => descending ? rows.OrderByDescending(j => j.Request.Number) : rows.OrderBy(j => j.Request.Number),
				"employee" => descending ? rows.OrderByDescending(j => j.PersonName) : rows.OrderBy(j => j.PersonName),
				"type" => descending ? rows.OrderByDescending(j => j.Request.TypeId) : rows.OrderBy(j => j.Request.TypeId),
				"start" => descending ? rows.OrderByDescending(j => j.Request.StartDate) : rows.OrderBy(j => j.Request.StartDate),
				"end" => descending ? rows.OrderByDescending(j => j.Request.EndDate) : rows.OrderBy(j => j.Request.EndDate),
				"days" => descending
					? rows.OrderByDescending(j => j.Request.EndDate.DayNumber - j.Request.StartDate.DayNumber)
					: rows.OrderBy(j => j.Request.EndDate.DayNumber - j.Request.StartDate.DayNumber),
				// Past, current, upcoming.
				"when" => descending
					? rows.OrderByDescending(j => j.Request.StartDate > today ? Upcoming : j.Request.EndDate >= today ? Current : Past)
					: rows.OrderBy(j => j.Request.StartDate > today ? Upcoming : j.Request.EndDate >= today ? Current : Past),
				"status" => descending ? rows.OrderByDescending(j => j.Request.StatusId) : rows.OrderBy(j => j.Request.StatusId),
				// Requests without an approver come last either way.
				"approver" => descending
					? rows.OrderBy(j => j.ApproverName == null).ThenByDescending(j => j.ApproverName)
					: rows.OrderBy(j => j.ApproverName == null).ThenBy(j => j.ApproverName),
				"submitted" => descending ? rows.OrderByDescending(j => j.Request.CreationDate) : rows.OrderBy(j => j.Request.CreationDate),
				_ => null,
			};
			// Pending first, then the latest first day.
			ordered ??= rows.OrderBy(j => j.Request.StatusId != TimeOffStatus.Pending);
			return ordered.ThenByDescending(j => j.Request.StartDate).ThenByDescending(j => j.Request.Number);
		}

		private static TimeOffRowDto ToRow(Joined joined, int userId, DateOnly today)
		{
			var r = joined.Request;
			return new TimeOffRowDto
			{
				Id = r.Id, Number = r.Number, PersonName = joined.PersonName, TypeId = r.TypeId, OtherType = r.OtherType, StartDate = r.StartDate, EndDate = r.EndDate,
				Days = r.EndDate.DayNumber - r.StartDate.DayNumber + 1, WhenId = r.StartDate > today ? Upcoming : r.EndDate >= today ? Current : Past,
				StatusId = r.StatusId, ApproverName = joined.ApproverName, DecidedDate = r.DecidedDate, Note = r.Note, Reason = r.Reason, CreationDate = r.CreationDate,
				CanDecide = r.StatusId == TimeOffStatus.Pending && r.UserId != userId,
				CanCancel = r.UserId == userId && (r.StatusId == TimeOffStatus.Pending || (r.StatusId == TimeOffStatus.Approved && r.StartDate > today)),
			};
		}

		public async Task<TimeOffPageDto> ListAsync(int companyId, int userId, TimeOffQuery query, int page, int pageSize, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var rows = Matching(await mAccess.ReachAsync(companyId, userId, cancellationToken), userId, query, today);
			var total = await rows.CountAsync(cancellationToken);
			var items = await Sort(rows, query.Sort, query.Descending, today).Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue)).Take(pageSize)
				.ToListAsync(cancellationToken);
			return new TimeOffPageDto { Items = items.Select(j => ToRow(j, userId, today)).ToList(), TotalMatching = total };
		}

		public async Task<TimeOffSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var company = Team(await mAccess.ReachAsync(companyId, userId, cancellationToken));
			var mine = company.Where(r => r.UserId == userId);
			var newYear = new DateOnly(today.Year, 1, 1);
			var taken = await mine.Where(r => r.StatusId == TimeOffStatus.Approved && r.StartDate <= today && r.EndDate >= newYear)
				.Select(r => new { r.StartDate, r.EndDate }).ToListAsync(cancellationToken);
			return new TimeOffSummaryDto
			{
				Today = today,
				Mine = new TimeOffMineDto
				{
					Pending = await mine.CountAsync(r => r.StatusId == TimeOffStatus.Pending, cancellationToken),
					UpcomingApproved = await mine.CountAsync(r => r.StatusId == TimeOffStatus.Approved && r.StartDate > today, cancellationToken),
					DaysThisYear = taken.Sum(t => (t.EndDate < today ? t.EndDate : today).DayNumber - (t.StartDate > newYear ? t.StartDate : newYear).DayNumber + 1),
					Denied = await mine.CountAsync(r => r.StatusId == TimeOffStatus.Denied, cancellationToken),
				},
				Team = new TimeOffTeamDto
				{
					AwaitingApproval = await company.CountAsync(r => r.StatusId == TimeOffStatus.Pending && r.UserId != userId, cancellationToken),
					OutToday = await company.CountAsync(r => r.StatusId == TimeOffStatus.Approved && r.StartDate <= today && r.EndDate >= today, cancellationToken),
					UpcomingApproved = await company.CountAsync(r => r.StatusId == TimeOffStatus.Approved && r.StartDate > today, cancellationToken),
					Requests = await company.CountAsync(cancellationToken),
				},
			};
		}

		public Task<TimeOffResult> CreateAsync(int companyId, int userId, TimeOffCreateDto request, CancellationToken cancellationToken) =>
			SubmitAsync(companyId, userId, request, null, cancellationToken);

		public Task<TimeOffResult> CreateAsync(int companyId, int userId, TimeOffCreateDto request, Func<int, Task> inTransaction, CancellationToken cancellationToken) =>
			SubmitAsync(companyId, userId, request, inTransaction, cancellationToken);

		private async Task<TimeOffResult> SubmitAsync(int companyId, int userId, TimeOffCreateDto request, Func<int, Task>? inTransaction, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			DateOnly start = request.StartDate!.Value, end = request.EndDate!.Value;
			var first = new DateOnly(TimeOffLimits.FirstYear, 1, 1);
			var last = today.AddYears(TimeOffLimits.YearsAhead);
			if (start < first || start > last) return OutOfRange(nameof(request.StartDate));
			if (end > last) return OutOfRange(nameof(request.EndDate));

			var id = 0;
			var result = await InTransactionAsync(async () =>
			{
				// The number comes first: the counter row stays locked, so two requests cannot both pass the check below.
				var number = await NextNumberAsync(companyId, cancellationToken);
				var taken = await Company(companyId)
					.Where(r => r.UserId == userId && (r.StatusId == TimeOffStatus.Pending || r.StatusId == TimeOffStatus.Approved) && r.StartDate <= end && r.EndDate >= start)
					.OrderBy(r => r.StartDate).FirstOrDefaultAsync(cancellationToken);
				if (taken != null) return new(TimeOffOutcome.RequestOverlaps, Field: nameof(request.StartDate), Message: Overlap(taken, today));

				var row = new TimeOffRequest
				{
					CompanyId = companyId, Number = number, UserId = userId, TypeId = request.TypeId!.Value, OtherType = WorkOrderRules.Text(request.OtherType),
					StartDate = start, EndDate = end, Reason = WorkOrderRules.Text(request.Reason), StatusId = TimeOffStatus.Pending, CreationDate = Now(),
				};
				mRepository.Create(row);
				await mRepository.SaveAsync(cancellationToken);
				mRepository.Create(Change(row.Id, null, TimeOffStatus.Pending, userId, null));
				await mRepository.SaveAsync(cancellationToken);
				id = row.Id;
				if (inTransaction != null) await inTransaction(row.Id);
				return new(TimeOffOutcome.Done);
			}, cancellationToken);
			if (result.Outcome != TimeOffOutcome.Done) return result;
			mLogger.LogInformation("Time-off request {RequestId} of company {CompanyId} was submitted", id, companyId);
			return await ReadAsync(companyId, userId, id, cancellationToken);
		}

		public Task<TimeOffResult> DecideAsync(int companyId, int userId, int id, bool approve, string? note, CancellationToken cancellationToken)
		{
			var text = WorkOrderRules.Text(note);
			if (!approve && text == null) return Task.FromResult(new TimeOffResult(TimeOffOutcome.Invalid, Field: "Note", Message: "Add a note that explains the denial."));
			var target = approve ? TimeOffStatus.Approved : TimeOffStatus.Denied;
			return ChangeStatusAsync(companyId, userId, id, async row =>
			{
				if (row.UserId == userId) return new(TimeOffOutcome.OwnRequest);
				// The same decision once more: the first answer was lost.
				if (row.StatusId == target && row.DecidedByUserId == userId && row.Note == text) return new(TimeOffOutcome.Done);
				if (row.StatusId != TimeOffStatus.Pending) return await NotPendingAsync(row, cancellationToken);
				mRepository.Create(Change(id, row.StatusId, target, userId, text));
				row.StatusId = target;
				row.DecidedByUserId = userId;
				row.DecidedDate = Now();
				row.Note = text;
				await mRepository.SaveAsync(cancellationToken);
				return new(TimeOffOutcome.Done);
			}, cancellationToken);
		}

		public Task<TimeOffResult> CancelAsync(int companyId, int userId, int id, CancellationToken cancellationToken) =>
			ChangeStatusAsync(companyId, userId, id, async row =>
			{
				if (row.UserId != userId) return new(TimeOffOutcome.NotOwnRequest);
				if (row.StatusId == TimeOffStatus.Cancelled) return new(TimeOffOutcome.Done);
				if (row.StatusId == TimeOffStatus.Denied) return await NotPendingAsync(row, cancellationToken);
				if (row.StatusId == TimeOffStatus.Approved && row.StartDate <= await TodayAsync(companyId, cancellationToken)) return new(TimeOffOutcome.RequestStarted);
				// The approver and the note stay: they belong to the decision, the cancellation is in the changes.
				mRepository.Create(Change(id, row.StatusId, TimeOffStatus.Cancelled, userId, null));
				row.StatusId = TimeOffStatus.Cancelled;
				await mRepository.SaveAsync(cancellationToken);
				return new(TimeOffOutcome.Done);
			}, cancellationToken);

		private async Task<TimeOffResult> ChangeStatusAsync(int companyId, int userId, int id, Func<TimeOffRequest, Task<TimeOffResult>> work,
			CancellationToken cancellationToken)
		{
			var result = await InTransactionAsync(async () =>
			{
				// Lock the row first: whoever comes second reads what the first one did.
				await mRepository.DbContext.Database.ExecuteSqlAsync($"""SELECT 1 FROM time_off_request WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE""", cancellationToken);
				var row = await mRepository.GetQueryable<TimeOffRequest>(r => r.Id == id && r.CompanyId == companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
				// A request outside the caller's level answers like one that does not exist.
				return row == null || !await mAccess.SeesPersonAsync(await mAccess.ReachAsync(companyId, userId, cancellationToken), row.UserId, cancellationToken)
					? new(TimeOffOutcome.RequestNotFound) : await work(row);
			}, cancellationToken);
			return result.Outcome == TimeOffOutcome.Done ? await ReadAsync(companyId, userId, id, cancellationToken) : result;
		}

		private async Task<TimeOffResult> NotPendingAsync(TimeOffRequest row, CancellationToken cancellationToken)
		{
			if (row.StatusId == TimeOffStatus.Cancelled) return new(TimeOffOutcome.RequestNotPending, Message: "Cancelled by the employee.");
			var name = await mRepository.GetQueryable<User>(u => u.Id == row.DecidedByUserId).AsNoTracking().Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken);
			var verb = row.StatusId == TimeOffStatus.Approved ? "approved" : "denied";
			return new(TimeOffOutcome.RequestNotPending, Message: $"Already {verb} by {name ?? "someone else"}.");
		}

		private async Task<TimeOffResult> ReadAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var found = await Join(Company(companyId).Where(r => r.Id == id)).SingleAsync(cancellationToken);
			return new(TimeOffOutcome.Done, ToRow(found, userId, today));
		}

		private static TimeOffResult OutOfRange(string field) => new(TimeOffOutcome.Invalid, Field: field,
			Message: $"Check the year: a day from {TimeOffLimits.FirstYear} to {TimeOffLimits.YearsAhead} years ahead.");

		private static string Overlap(TimeOffRequest taken, DateOnly today)
		{
			string Day(DateOnly d) => d.ToString(d.Year == today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture);
			var days = taken.StartDate == taken.EndDate ? $"on {Day(taken.StartDate)}" : $"from {Day(taken.StartDate)} to {Day(taken.EndDate)}";
			return $"You already have TO-{taken.Number} {days}.";
		}

		private TimeOffRequestChange Change(int requestId, short? from, short to, int userId, string? note) => new()
		{
			RequestId = requestId, FromStatusId = from, ToStatusId = to, Note = note, ChangedByUserId = userId, ChangedDate = Now(),
		};

		private async Task<int> NextNumberAsync(int companyId, CancellationToken cancellationToken) =>
			// ToListAsync, not Single: that would wrap the statement in a subquery, which INSERT ... RETURNING cannot be.
			(await mRepository.DbContext.Database.SqlQuery<int>($"""
				INSERT INTO time_off_request_counter ("CompanyId", "LastNumber")
				VALUES ({companyId}, {TimeOffLimits.FirstNumber})
				ON CONFLICT ("CompanyId") DO UPDATE SET "LastNumber" = time_off_request_counter."LastNumber" + 1
				RETURNING "LastNumber" AS "Value"
				""").ToListAsync(cancellationToken)).Single();

		private async Task<TimeOffResult> InTransactionAsync(Func<Task<TimeOffResult>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var result = new TimeOffResult(TimeOffOutcome.Done);
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				result = await work();
				if (result.Outcome == TimeOffOutcome.Done) await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return result;
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken)
		{
			var zoneId = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zoneId, mTime.GetUtcNow(), out var known);
			if (!known) mLogger.LogWarning("Time zone {TimeZoneId} of company {CompanyId} is not known on this machine; UTC is used for time off.", zoneId, companyId);
			return today;
		}

		private DateTime Now() => mTime.GetUtcNow().UtcDateTime;

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
		private readonly ILogger<TimeOffService> mLogger;
	}
}
