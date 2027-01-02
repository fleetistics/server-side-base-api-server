using System.Globalization;
using api_server.CompanySettings;
using api_server.Services.Notifications;
using db_model.Companies;
using db_model.ScheduledReports;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

using api_server.OrgAccess;

namespace api_server.ScheduledReports
{
	public enum ScheduledReportOutcome
	{
		Done,
		Invalid,
		ScheduleNotFound,
		RunNotFound,
		ScheduleChanged,
		TooManySchedules,
		PortalAddressMissing,
	}

	public sealed record ScheduledReportResult(ScheduledReportOutcome Outcome, int Id = 0, IDictionary<string, string[]>? Errors = null);

	/// <summary>The schedules and runs of one company. Every query is filtered by it; a foreign, deleted or missing id is the same "not found".</summary>
	public interface IScheduledReportsService
	{
		Task<ScheduledReportOptionsDto> OptionsAsync(int companyId, CancellationToken cancellationToken);
		Task<List<ReportMemberDto>> MembersAsync(int companyId, int userId, string? search, CancellationToken cancellationToken);
		Task<ScheduledReportSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<ReportSchedulePageDto> ListAsync(int companyId, int userId, string? search, string? show, int page, CancellationToken cancellationToken);
		Task<ReportScheduleDto?> ReadAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		/// <summary><paramref name="portalUrl"/> is null when the address of the portal is not known.</summary>
		Task<ScheduledReportResult> CreateAsync(int companyId, int userId, ReportScheduleSaveDto request, string? portalUrl, CancellationToken cancellationToken);
		Task<ScheduledReportResult> UpdateAsync(int companyId, int userId, int id, ReportScheduleSaveDto request, string? portalUrl, CancellationToken cancellationToken);
		Task<ScheduledReportResult> PauseAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<ScheduledReportResult> ResumeAsync(int companyId, int userId, int id, ReportScheduleResumeDto request, CancellationToken cancellationToken);
		Task<ScheduledReportResult> DeleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		/// <summary>The Id of the result is the new run.</summary>
		Task<ScheduledReportResult> SendNowAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<ReportRunPageDto> RunsAsync(int companyId, int userId, int? scheduleId, int page, CancellationToken cancellationToken);
		Task<ReportRunDto?> RunAsync(int companyId, int userId, int runId, CancellationToken cancellationToken);
		/// <summary>The stored file of a run and the name to download it as; null when there is none.</summary>
		Task<(string FileName, string DownloadName)?> FileAsync(int companyId, int userId, int runId, CancellationToken cancellationToken);
	}

	public sealed class ScheduledReportsService(IRepository repository, ICompanySettingsService settings, TimeProvider time,
		ILogger<ScheduledReportsService> logger, api_server.OrgAccess.IOrgAccessService access) : IScheduledReportsService
	{
		private const int LockClass = 48_001;
		private const int PickerRows = 20;
		private static readonly string[] DownloadNames = ["maintenance-orders", "service-schedules", "expenses", "fuel-transactions"];

		private IQueryable<ReportSchedule> Schedules(int companyId) => repository.GetQueryable<ReportSchedule>(s => s.CompanyId == companyId && s.DeletedDate == null);
		private IQueryable<ReportScheduleRecipient> Recipients(int companyId) => repository.GetQueryable<ReportScheduleRecipient>(r => r.CompanyId == companyId);
		private IQueryable<ReportRun> Runs(int companyId) => repository.GetQueryable<ReportRun>(r => r.CompanyId == companyId);

		// The level rule: the schedules of oneself and of the people one sees; their runs, and the runs one is a recipient of.
		private IQueryable<ReportSchedule> Seen(OrgReach reach, IQueryable<ReportSchedule> schedules) => access.People(reach, schedules, s => (int?)s.ResponsibleUserId);

		private IQueryable<ReportRun> SeenRuns(OrgReach reach)
		{
			var runs = Runs(reach.CompanyId);
			if (reach.IsAll) return runs;
			var schedules = Seen(reach, repository.GetQueryable<ReportSchedule>(s => s.CompanyId == reach.CompanyId)).Select(s => s.Id);
			var received = repository.GetQueryable<ReportRunRecipient>(p => p.CompanyId == reach.CompanyId && p.UserId == reach.UserId).Select(p => p.RunId);
			return runs.Where(r => schedules.Contains(r.ScheduleId) || received.Contains(r.Id));
		}

		// Active members of the company whose user is Active, as KioskPeople.Members.
		private IQueryable<User> Members(int companyId)
		{
			var memberships = repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
				&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking();
			return repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking().Where(u => memberships.Any(m => m.UserId == u.Id));
		}

		public async Task<ScheduledReportOptionsDto> OptionsAsync(int companyId, CancellationToken cancellationToken) => new()
		{
			TimeZone = await settings.GetTimeZoneIdAsync(companyId, cancellationToken),
			Reports = ScheduledReportKind.Names.Select((name, i) => new ScheduledReportKindDto
			{
				Id = (short)(i + 1),
				Name = name,
				Periods = ScheduledReportKind.HasPeriod((short)(i + 1))
					? ReportPeriod.Names.Select((period, j) => new ScheduledReportPeriodDto { Id = (short)(j + 1), Name = period }).ToList()
					: [],
			}).ToList(),
		};

		public async Task<List<ReportMemberDto>> MembersAsync(int companyId, int userId, string? search, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var members = access.People(reach, Members(companyId), u => (int?)u.Id);
			if (!string.IsNullOrWhiteSpace(search))
			{
				var term = search.Trim().ToLower();
				members = members.Where(u => EF.Functions.Collate(u.DisplayName, "default").ToLower().Contains(term));
			}
			var found = await members.OrderBy(u => u.DisplayName).ThenBy(u => u.Id).Take(PickerRows).Select(u => new { u.Id, u.DisplayName, u.Email }).ToListAsync(cancellationToken);
			return found.Select(u => new ReportMemberDto { Id = u.Id, Name = u.DisplayName, HasEmail = UserEmailDestinationResolver.IsBareAddress(u.Email?.Trim()) }).ToList();
		}

		/// <summary>The schedules a summary figure counts; the list filters by the same condition.</summary>
		private IQueryable<ReportSchedule> Shown(IQueryable<ReportSchedule> schedules, string? show)
		{
			if (show == null) return schedules;
			var active = schedules.Where(s => s.StatusId == ReportScheduleStatus.Active);
			if (show != "due") return active;
			var soon = time.GetUtcNow().UtcDateTime.AddDays(7);
			return active.Where(s => s.NextRun <= soon);
		}

		public async Task<ScheduledReportSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var schedules = Seen(reach, Schedules(companyId)).AsNoTracking();
			return new ScheduledReportSummaryDto
			{
				Total = await schedules.CountAsync(cancellationToken),
				Active = await Shown(schedules, "active").CountAsync(cancellationToken),
				DueIn7Days = await Shown(schedules, "due").CountAsync(cancellationToken),
				Recipients = await access.People(reach, Recipients(companyId), r => (int?)r.UserId).AsNoTracking().Where(r => schedules.Any(s => s.Id == r.ScheduleId)).Select(r => r.UserId).Distinct()
					.CountAsync(cancellationToken),
			};
		}

		public async Task<ReportSchedulePageDto> ListAsync(int companyId, int userId, string? search, string? show, int page, CancellationToken cancellationToken)
		{
			// At most a hundred per company, so the search over report, frequency and names is made here.
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var schedules = Seen(reach, Schedules(companyId)).AsNoTracking();
			var all = await schedules.CountAsync(cancellationToken);
			var matching = await Shown(schedules, show).OrderByDescending(s => s.Id).ToListAsync(cancellationToken);
			if (!string.IsNullOrWhiteSpace(search))
			{
				var term = search.Trim();
				var people = await (from r in access.People(reach, Recipients(companyId), r => (int?)r.UserId).AsNoTracking()
					join u in repository.GetQueryable<User>().AsNoTracking() on r.UserId equals u.Id
					select new { r.ScheduleId, u.DisplayName }).ToListAsync(cancellationToken);
				var named = people.Where(p => p.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase)).Select(p => p.ScheduleId).ToHashSet();
				matching = matching.Where(s => named.Contains(s.Id)
					|| ScheduledReportKind.Names[s.ReportId - 1].Contains(term, StringComparison.OrdinalIgnoreCase)
					|| ReportTimes.Frequency(s).Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
			}
			var shown = matching.Skip((page - 1) * ScheduledReportLimits.PageSize).Take(ScheduledReportLimits.PageSize).ToList();
			return new ReportSchedulePageDto { Schedules = await ToDtosAsync(reach, shown, cancellationToken), Total = matching.Count, All = all };
		}

		public async Task<ReportScheduleDto?> ReadAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var schedule = await Seen(reach, Schedules(companyId)).AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
			return schedule == null ? null : (await ToDtosAsync(reach, [schedule], cancellationToken))[0];
		}

		private async Task<List<ReportScheduleDto>> ToDtosAsync(OrgReach reach, List<ReportSchedule> schedules, CancellationToken cancellationToken)
		{
			var companyId = reach.CompanyId;
			var ids = schedules.Select(s => s.Id).ToList();
			var people = await (from r in access.People(reach, Recipients(companyId), r => (int?)r.UserId).AsNoTracking().Where(r => ids.Contains(r.ScheduleId))
				join u in repository.GetQueryable<User>().AsNoTracking() on r.UserId equals u.Id
				orderby u.DisplayName
				select new { r.ScheduleId, r.UserId, u.DisplayName }).ToListAsync(cancellationToken);
			var userIds = people.Select(p => p.UserId).Distinct().ToList();
			var members = (await Members(companyId).Where(u => userIds.Contains(u.Id)).Select(u => u.Id).ToListAsync(cancellationToken)).ToHashSet();
			var latest = await Runs(companyId).Where(r => ids.Contains(r.ScheduleId)).GroupBy(r => r.ScheduleId).Select(g => g.Max(r => r.Id)).ToListAsync(cancellationToken);
			var runs = await RowsAsync(reach, await Runs(companyId).AsNoTracking().Where(r => latest.Contains(r.Id)).ToListAsync(cancellationToken), cancellationToken);
			var lastRuns = runs.ToDictionary(r => r.ScheduleId);

			return schedules.Select(s => new ReportScheduleDto
			{
				Id = s.Id, ReportId = s.ReportId, ReportName = ScheduledReportKind.Names[s.ReportId - 1], CadenceId = s.CadenceId, Weekday = s.Weekday, MonthDay = s.MonthDay,
				StartDate = s.StartDate, Time = s.LocalTime.ToString("HH:mm", CultureInfo.InvariantCulture), TimeZone = s.ZoneId, PeriodId = s.PeriodId, NextRun = s.NextRun,
				StatusId = s.StatusId, PauseReasonId = s.PauseReasonId, Version = s.Version, LastRun = lastRuns.GetValueOrDefault(s.Id),
				Recipients = people.Where(p => p.ScheduleId == s.Id)
					.Select(p => new ReportScheduleRecipientDto { Id = p.UserId, Name = p.DisplayName, IsMember = members.Contains(p.UserId) }).ToList(),
			}).ToList();
		}

		private sealed record Checked(TimeOnly Time, int[] Recipients, string ZoneId, TimeZoneInfo Zone, DateTime? Next);

		private async Task<(Checked? Value, Dictionary<string, string[]> Errors)> CheckAsync(int companyId, int userId, ReportScheduleSaveDto request, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var errors = new Dictionary<string, string[]>();
			if (request.ReportId < 1 || request.ReportId > ScheduledReportKind.Max) errors["ReportId"] = ["Select a report."];
			else if (ScheduledReportKind.HasPeriod(request.ReportId) && request.PeriodId is not (>= 1 and <= ReportPeriod.Max)) errors["PeriodId"] = ["Select the period of the data."];
			if (request.CadenceId < 1 || request.CadenceId > ReportCadence.Max) errors["CadenceId"] = ["Select how often."];
			if (request.CadenceId == ReportCadence.Weekly && request.Weekday is not (>= 0 and <= 6)) errors["Weekday"] = ["Select a day of the week."];
			if (request.CadenceId == ReportCadence.Monthly && request.MonthDay is not (>= 1 and <= 28)) errors["MonthDay"] = ["Select a day from 1 to 28."];
			if (!TimeOnly.TryParseExact(request.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) errors["Time"] = ["Enter a time."];
			var dated = request.CadenceId is ReportCadence.Once or ReportCadence.Daily;
			if (request.CadenceId == ReportCadence.Once && request.StartDate == null) errors["StartDate"] = ["Enter the date."];
			else if (dated && request.StartDate is { Year: < ScheduledReportLimits.MinYear or > ScheduledReportLimits.MaxYear }) errors["StartDate"] = ["Enter a valid date."];

			var recipients = (request.RecipientIds ?? []).Distinct().ToArray();
			if (recipients.Length == 0) errors["RecipientIds"] = ["Add at least one recipient."];
			else if (recipients.Length > ScheduledReportLimits.Recipients) errors["RecipientIds"] = [$"At most {ScheduledReportLimits.Recipients} recipients."];
			else if (await access.People(reach, Members(companyId), u => (int?)u.Id).Where(u => recipients.Contains(u.Id)).CountAsync(cancellationToken) != recipients.Length)
			{
				errors["RecipientIds"] = ["Only active members of the company can get a report. Remove the others."];
			}

			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var zone = ReportTimes.Zone(zoneId);
			if (errors.Count > 0) return (null, errors);

			var draft = new ReportSchedule
			{
				CadenceId = request.CadenceId, Weekday = request.Weekday, MonthDay = request.MonthDay, StartDate = request.StartDate, LocalTime = at, ZoneId = zoneId, PortalUrl = "",
			};
			var next = ReportTimes.Next(draft, zone, time.GetUtcNow().UtcDateTime);
			if (next == null) return (null, new() { ["StartDate"] = ["This date and time have passed."] });
			return (new Checked(at, recipients, zoneId, zone, next), errors);
		}

		private static void Apply(ReportSchedule schedule, ReportScheduleSaveDto request, Checked value, string portalUrl)
		{
			schedule.ReportId = request.ReportId;
			schedule.CadenceId = request.CadenceId;
			schedule.Weekday = request.CadenceId == ReportCadence.Weekly ? request.Weekday : null;
			schedule.MonthDay = request.CadenceId == ReportCadence.Monthly ? request.MonthDay : null;
			schedule.StartDate = request.CadenceId is ReportCadence.Once or ReportCadence.Daily ? request.StartDate : null;
			schedule.LocalTime = value.Time;
			schedule.PeriodId = ScheduledReportKind.HasPeriod(request.ReportId) ? request.PeriodId : null;
			schedule.ZoneId = value.ZoneId;
			schedule.PortalUrl = portalUrl;
		}

		public async Task<ScheduledReportResult> CreateAsync(int companyId, int userId, ReportScheduleSaveDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			var (value, errors) = await CheckAsync(companyId, userId, request, cancellationToken);
			if (value == null) return new(ScheduledReportOutcome.Invalid, Errors: errors);
			if (portalUrl == null) return new(ScheduledReportOutcome.PortalAddressMissing);

			return await InTransactionAsync(async () =>
			{
				// Two new schedules of one company wait for each other, so the limit holds.
				await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				if (await Schedules(companyId).CountAsync(cancellationToken) >= ScheduledReportLimits.Schedules) return new(ScheduledReportOutcome.TooManySchedules);
				var schedule = new ReportSchedule
				{
					CompanyId = companyId, ZoneId = value.ZoneId, PortalUrl = portalUrl, StatusId = ReportScheduleStatus.Active, NextRun = value.Next,
					CreatedByUserId = userId, ResponsibleUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime, Version = 1,
				};
				Apply(schedule, request, value, portalUrl);
				repository.Create(schedule);
				await repository.SaveAsync(cancellationToken);
				foreach (var id in value.Recipients) repository.Create(new ReportScheduleRecipient { ScheduleId = schedule.Id, UserId = id, CompanyId = companyId });
				await repository.SaveAsync(cancellationToken);
				logger.LogInformation("Scheduled report {ScheduleId} was created", schedule.Id);
				return new ScheduledReportResult(ScheduledReportOutcome.Done, schedule.Id);
			}, cancellationToken);
		}

		public async Task<ScheduledReportResult> UpdateAsync(int companyId, int userId, int id, ReportScheduleSaveDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			if (!await Seen(reach, Schedules(companyId)).AnyAsync(s => s.Id == id, cancellationToken)) return new(ScheduledReportOutcome.ScheduleNotFound);
			var (value, errors) = await CheckAsync(companyId, userId, request, cancellationToken);
			if (value == null) return new(ScheduledReportOutcome.Invalid, Errors: errors);
			if (portalUrl == null) return new(ScheduledReportOutcome.PortalAddressMissing);

			return await ChangeAsync(companyId, userId, id, async schedule =>
			{
				if (schedule.Version != request.Version) return new(ScheduledReportOutcome.ScheduleChanged);
				Apply(schedule, request, value, portalUrl);
				// A paused one stays paused; a completed one with a new time runs again.
				if (schedule.StatusId == ReportScheduleStatus.Completed) schedule.StatusId = ReportScheduleStatus.Active;
				schedule.NextRun = schedule.StatusId == ReportScheduleStatus.Active ? value.Next : null;
				schedule.Version++;
				// Recipients outside the caller's level stay: the caller never saw them.
				foreach (var old in await access.People(reach, Recipients(companyId), r => (int?)r.UserId).Where(r => r.ScheduleId == id).ToListAsync(cancellationToken))
				{
					if (!value.Recipients.Contains(old.UserId)) repository.Delete(old);
				}
				var kept = await Recipients(companyId).AsNoTracking().Where(r => r.ScheduleId == id).Select(r => r.UserId).ToListAsync(cancellationToken);
				foreach (var add in value.Recipients.Except(kept)) repository.Create(new ReportScheduleRecipient { ScheduleId = id, UserId = add, CompanyId = companyId });
				await repository.SaveAsync(cancellationToken);
				return new ScheduledReportResult(ScheduledReportOutcome.Done, id);
			}, cancellationToken);
		}

		public Task<ScheduledReportResult> PauseAsync(int companyId, int userId, int id, CancellationToken cancellationToken) => ChangeAsync(companyId, userId, id, async schedule =>
		{
			if (schedule.StatusId == ReportScheduleStatus.Active)
			{
				schedule.StatusId = ReportScheduleStatus.Paused;
				schedule.PauseReasonId = ReportPauseReason.ByUser;
				schedule.NextRun = null;
				schedule.Version++;
				await repository.SaveAsync(cancellationToken);
			}
			return new ScheduledReportResult(ScheduledReportOutcome.Done, id);
		}, cancellationToken);

		public async Task<ScheduledReportResult> ResumeAsync(int companyId, int userId, int id, ReportScheduleResumeDto request, CancellationToken cancellationToken)
		{
			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			return await ChangeAsync(companyId, userId, id, async schedule =>
			{
				if (schedule.StatusId == ReportScheduleStatus.Active) return new(ScheduledReportOutcome.Done, id);
				if (schedule.CadenceId == ReportCadence.Once && request.StartDate is { } day)
				{
					if (day.Year is < ScheduledReportLimits.MinYear or > ScheduledReportLimits.MaxYear) return Invalid("StartDate", "Enter a valid date.");
					schedule.StartDate = day;
				}
				schedule.ZoneId = zoneId;
				// From now: nothing is caught up.
				var next = ReportTimes.Next(schedule, ReportTimes.Zone(zoneId), time.GetUtcNow().UtcDateTime);
				if (next == null) return Invalid("StartDate", "This time has passed. Enter a new date.");
				if (!await Members(companyId).AnyAsync(u => u.Id == schedule.ResponsibleUserId, cancellationToken)) schedule.ResponsibleUserId = userId;
				schedule.StatusId = ReportScheduleStatus.Active;
				schedule.PauseReasonId = null;
				schedule.NextRun = next;
				schedule.Version++;
				await repository.SaveAsync(cancellationToken);
				return new ScheduledReportResult(ScheduledReportOutcome.Done, id);
			}, cancellationToken);
		}

		public Task<ScheduledReportResult> DeleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken) => ChangeAsync(companyId, userId, id, async schedule =>
		{
			var now = time.GetUtcNow().UtcDateTime;
			schedule.DeletedDate = now;
			schedule.NextRun = null;
			schedule.Version++;
			await repository.SaveAsync(cancellationToken);
			// What is not finished is cancelled; runs and files stay in the history.
			await Runs(companyId).Where(r => r.ScheduleId == id && r.StatusId == ReportRunStatus.Waiting)
				.ExecuteUpdateAsync(set => set.SetProperty(r => r.StatusId, ReportRunStatus.Canceled).SetProperty(r => r.FinishedDate, now)
					.SetProperty(r => r.LeaseUntil, (DateTime?)null).SetProperty(r => r.Problem, "The schedule was deleted."), cancellationToken);
			var runs = Runs(companyId).Where(r => r.ScheduleId == id);
			await repository.GetQueryable<ReportRunRecipient>(p => p.CompanyId == companyId && p.EmailStatusId == ReportEmailStatus.Waiting && runs.Any(r => r.Id == p.RunId))
				.ExecuteUpdateAsync(set => set.SetProperty(p => p.EmailStatusId, ReportEmailStatus.Canceled).SetProperty(p => p.Problem, "The schedule was deleted."),
					cancellationToken);
			return new ScheduledReportResult(ScheduledReportOutcome.Done, id);
		}, cancellationToken);

		public async Task<ScheduledReportResult> SendNowAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			return await ChangeAsync(companyId, userId, id, async schedule =>
			{
				// The zone as it is now; the schedule and its next run stay as they are.
				repository.DbContext.Entry(schedule).State = EntityState.Detached;
				schedule.ZoneId = zoneId;
				var now = time.GetUtcNow().UtcDateTime;
				var run = await ReportRuns.AddAsync(repository, schedule, now, userId, now, cancellationToken);
				return new ScheduledReportResult(ScheduledReportOutcome.Done, run.Id);
			}, cancellationToken);
		}

		private Task<ScheduledReportResult> InTransactionAsync(Func<Task<ScheduledReportResult>> work, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var result = await work();
				// A refusal leaves nothing behind.
				if (result.Outcome == ScheduledReportOutcome.Done) await transaction.CommitAsync(cancellationToken);
				return result;
			});
		}

		/// <summary>A schedule of the company, locked against the worker and other people while it is changed.</summary>
		private Task<ScheduledReportResult> ChangeAsync(int companyId, int userId, int id, Func<ReportSchedule, Task<ScheduledReportResult>> work, CancellationToken cancellationToken) =>
			InTransactionAsync(async () =>
			{
				var locked = await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM report_schedule WHERE "Id" = {id} AND "CompanyId" = {companyId} AND "DeletedDate" IS NULL FOR UPDATE
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return new(ScheduledReportOutcome.ScheduleNotFound);
				var reach = await access.ReachAsync(companyId, userId, cancellationToken);
				if (!await Seen(reach, Schedules(companyId)).AnyAsync(s => s.Id == id, cancellationToken)) return new(ScheduledReportOutcome.ScheduleNotFound);
				return await work(await Schedules(companyId).SingleAsync(s => s.Id == id, cancellationToken));
			}, cancellationToken);

		public async Task<ReportRunPageDto> RunsAsync(int companyId, int userId, int? scheduleId, int page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var runs = SeenRuns(reach).AsNoTracking();
			if (scheduleId is { } one) runs = runs.Where(r => r.ScheduleId == one);
			var total = await runs.CountAsync(cancellationToken);
			var found = await runs.OrderByDescending(r => r.Id).Skip((page - 1) * ScheduledReportLimits.PageSize).Take(ScheduledReportLimits.PageSize).ToListAsync(cancellationToken);
			return new ReportRunPageDto { Runs = await RowsAsync(reach, found, cancellationToken), Total = total };
		}

		public async Task<ReportRunDto?> RunAsync(int companyId, int userId, int runId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var run = await SeenRuns(reach).AsNoTracking().SingleOrDefaultAsync(r => r.Id == runId, cancellationToken);
			if (run == null) return null;
			var row = (await RowsAsync(reach, [run], cancellationToken))[0];
			var people = await access.People(reach, repository.GetQueryable<ReportRunRecipient>(p => p.RunId == runId && p.CompanyId == companyId), p => (int?)p.UserId).AsNoTracking()
				.OrderBy(p => p.Name).ThenBy(p => p.Id)
				.Select(p => new ReportRunRecipientDto { Id = p.Id, Name = p.Name, EmailStatusId = p.EmailStatusId, Problem = p.Problem, EmailDate = p.EmailDate })
				.ToListAsync(cancellationToken);
			return new ReportRunDto
			{
				Id = row.Id, ScheduleId = row.ScheduleId, ReportName = row.ReportName, Frequency = row.Frequency, PlannedTime = row.PlannedTime, FinishedDate = row.FinishedDate,
				IsManual = row.IsManual, RequestedBy = row.RequestedBy, PeriodId = row.PeriodId, FromDate = row.FromDate, ToDate = row.ToDate, TimeZone = row.TimeZone,
				StatusId = row.StatusId, RowCount = row.RowCount, SizeBytes = row.SizeBytes, Problem = row.Problem, HasFile = row.HasFile, People = row.People,
				Sent = row.Sent, Failed = row.Failed, Recipients = people,
			};
		}

		private async Task<List<ReportRunRowDto>> RowsAsync(OrgReach reach, List<ReportRun> runs, CancellationToken cancellationToken)
		{
			var companyId = reach.CompanyId;
			var ids = runs.Select(r => r.Id).ToList();
			var counts = await access.People(reach, repository.GetQueryable<ReportRunRecipient>(p => p.CompanyId == companyId && ids.Contains(p.RunId)), p => (int?)p.UserId).AsNoTracking()
				.GroupBy(p => new { p.RunId, p.EmailStatusId }).Select(g => new { g.Key.RunId, g.Key.EmailStatusId, Count = g.Count() }).ToListAsync(cancellationToken);
			var askers = runs.Select(r => r.RequestedByUserId ?? 0).Distinct().ToList();
			var names = await repository.GetQueryable<User>(u => askers.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName }).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
			return runs.Select(r => new ReportRunRowDto
			{
				Id = r.Id, ScheduleId = r.ScheduleId, ReportName = r.ReportName, Frequency = r.Frequency, PlannedTime = r.PlannedTime, FinishedDate = r.FinishedDate,
				IsManual = r.IsManual, RequestedBy = r.RequestedByUserId is { } by ? names.GetValueOrDefault(by) : null, PeriodId = r.PeriodId, FromDate = r.FromDate,
				ToDate = r.ToDate, TimeZone = r.ZoneId, // A file made with more than the caller sees is not offered to them, nor its size.
				StatusId = r.StatusId, RowCount = reach.Covers(r.ReachUnitIds) ? r.RowCount : null, SizeBytes = reach.Covers(r.ReachUnitIds) ? r.SizeBytes : null, Problem = r.Problem,
				HasFile = r.FileName != null && reach.Covers(r.ReachUnitIds),
				People = counts.Where(c => c.RunId == r.Id).Sum(c => c.Count),
				Sent = counts.Where(c => c.RunId == r.Id && c.EmailStatusId == ReportEmailStatus.Sent).Sum(c => c.Count),
				Failed = counts.Where(c => c.RunId == r.Id && c.EmailStatusId == ReportEmailStatus.Failed).Sum(c => c.Count),
			}).ToList();
		}

		public async Task<(string FileName, string DownloadName)?> FileAsync(int companyId, int userId, int runId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var run = await SeenRuns(reach).AsNoTracking().SingleOrDefaultAsync(r => r.Id == runId && r.FileName != null, cancellationToken);
			if (run == null || !reach.Covers(run.ReachUnitIds)) return null;
			var day = ReportTimes.LocalOf(run.PlannedTime, ReportTimes.Zone(run.ZoneId)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
			return (run.FileName!, $"{DownloadNames[run.ReportId - 1]}-{day}.csv");
		}

		private static ScheduledReportResult Invalid(string field, string text) =>
			new(ScheduledReportOutcome.Invalid, Errors: new Dictionary<string, string[]> { [field] = [text] });
	}
}
