using api_server.CompanySettings;
using api_server.FleetManagement;
using db_model.Companies;
using db_model.ScheduledReports;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.ScheduledReports
{
	/// <summary>
	/// Plans the runs, makes their files and hands the finished ones to <see cref="ReportDelivery"/>, which alone knows about email. Safe with several servers: a
	/// due schedule is locked while its run is added, and a file is made under a lease. A scope per pass. A failure of one schedule or run does not stop the others.
	/// Names, addresses, links and report data are never logged.
	/// </summary>
	public sealed class ScheduledReportWorker(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<ScheduledReportWorker> logger) : BackgroundService
	{
		private static readonly TimeSpan RunInterval = TimeSpan.FromSeconds(15);
		private static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);
		private const int Batch = 20;

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				await Task.Delay(RunInterval, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
				if (stoppingToken.IsCancellationRequested) return;
				await StepAsync("check", PauseAsync, stoppingToken);
				await StepAsync("time zone", RezoneAsync, stoppingToken);
				await StepAsync("plan", PlanAsync, stoppingToken);
				await StepAsync("files", MakeFilesAsync, stoppingToken);
				await StepAsync("delivery", (services, token) => services.GetRequiredService<ReportDelivery>().RunAsync(token), stoppingToken);
			}
		}

		private async Task StepAsync(string name, Func<IServiceProvider, CancellationToken, Task> step, CancellationToken cancellationToken)
		{
			try
			{
				using var scope = scopeFactory.CreateScope();
				await step(scope.ServiceProvider, cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
			catch (Exception ex)
			{
				logger.LogError("Scheduled reports: {Step} failed with {Error}", name, ex.GetType().Name);
			}
		}

		// Checked in every pass, not only when a schedule is due.
		private async Task PauseAsync(IServiceProvider services, CancellationToken cancellationToken)
		{
			var repository = services.GetRequiredService<IRepository>();
			var active = repository.GetQueryable<ReportSchedule>(s => s.StatusId == ReportScheduleStatus.Active && s.DeletedDate == null);
			var archived = repository.GetQueryable<Company>(c => c.StatusId == CompanyStatus.Archived);
			await PauseAsync(active.Where(s => archived.Any(c => c.Id == s.CompanyId)), ReportPauseReason.CompanyArchived, cancellationToken);

			var memberships = repository.GetQueryable<User2Company>(m => m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany);
			var users = repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active);
			await PauseAsync(active.Where(s => !memberships.Any(m => m.CompanyId == s.CompanyId && m.UserId == s.ResponsibleUserId && users.Any(u => u.Id == m.UserId))),
				ReportPauseReason.ResponsibleLeft, cancellationToken);
		}

		private static Task<int> PauseAsync(IQueryable<ReportSchedule> schedules, short reason, CancellationToken cancellationToken) =>
			schedules.ExecuteUpdateAsync(set => set.SetProperty(s => s.StatusId, ReportScheduleStatus.Paused).SetProperty(s => s.PauseReasonId, reason)
				.SetProperty(s => s.NextRun, (DateTime?)null).SetProperty(s => s.Version, s => s.Version + 1), cancellationToken);

		// A company that changed its time zone: the next run is calculated anew.
		private async Task RezoneAsync(IServiceProvider services, CancellationToken cancellationToken)
		{
			var repository = services.GetRequiredService<IRepository>();
			var settings = services.GetRequiredService<ICompanySettingsService>();
			var active = repository.GetQueryable<ReportSchedule>(s => s.StatusId == ReportScheduleStatus.Active && s.DeletedDate == null);
			var used = await active.AsNoTracking().Select(s => new { s.CompanyId, s.ZoneId }).Distinct().ToListAsync(cancellationToken);
			foreach (var company in used.GroupBy(u => u.CompanyId))
			{
				var zoneId = await settings.GetTimeZoneIdAsync(company.Key, cancellationToken);
				if (company.All(u => u.ZoneId == zoneId)) continue;
				var ids = await active.Where(s => s.CompanyId == company.Key && s.ZoneId != zoneId).AsNoTracking().Select(s => s.Id).ToListAsync(cancellationToken);
				foreach (var id in ids)
				{
					await OneAsync(repository, id, async (schedule, now) =>
					{
						var zone = ReportTimes.Zone(zoneId);
						// A time that is due already is planned first, with the zone it was calculated with.
						if (schedule.NextRun <= now || schedule.ZoneId == zoneId) return;
						schedule.NextRun = schedule.CadenceId == ReportCadence.Once
							? ReportTimes.ToUtc(schedule.StartDate!.Value, schedule.LocalTime, zone)
							: ReportTimes.Next(schedule, zone, now);
						schedule.ZoneId = zoneId;
						await repository.SaveAsync(cancellationToken);
					}, cancellationToken);
				}
			}
		}

		private async Task PlanAsync(IServiceProvider services, CancellationToken cancellationToken)
		{
			var repository = services.GetRequiredService<IRepository>();
			var now = time.GetUtcNow().UtcDateTime;
			var due = await repository.GetQueryable<ReportSchedule>(s => s.StatusId == ReportScheduleStatus.Active && s.DeletedDate == null && s.NextRun <= now)
				.AsNoTracking().OrderBy(s => s.NextRun).Take(Batch).Select(s => s.Id).ToListAsync(cancellationToken);
			foreach (var id in due)
			{
				try
				{
					await OneAsync(repository, id, async (schedule, at) =>
					{
						if (schedule.NextRun is not { } next || next > at) return;
						var zone = ReportTimes.Zone(schedule.ZoneId);
						var planned = ReportTimes.LatestPassed(schedule, zone, next, at);
						await ReportRuns.AddAsync(repository, schedule, planned, null, at, cancellationToken);
						if (schedule.CadenceId == ReportCadence.Once)
						{
							schedule.StatusId = ReportScheduleStatus.Completed;
							schedule.NextRun = null;
						}
						else schedule.NextRun = ReportTimes.Next(schedule, zone, at);
						await repository.SaveAsync(cancellationToken);
					}, cancellationToken);
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					logger.LogError("Scheduled report {ScheduleId} could not be planned: {Error}", id, ex.GetType().Name);
				}
			}
		}

		/// <summary>One active schedule in its own transaction, locked; skipped when another server or a person holds it.</summary>
		private async Task OneAsync(IRepository repository, int id, Func<ReportSchedule, DateTime, Task> work, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var locked = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM report_schedule
					WHERE "Id" = {id} AND "StatusId" = {ReportScheduleStatus.Active} AND "DeletedDate" IS NULL
					FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return;
				var schedule = await repository.GetQueryable<ReportSchedule>(s => s.Id == id).SingleAsync(cancellationToken);
				await work(schedule, time.GetUtcNow().UtcDateTime);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		private async Task MakeFilesAsync(IServiceProvider services, CancellationToken cancellationToken)
		{
			var repository = services.GetRequiredService<IRepository>();
			var now = time.GetUtcNow().UtcDateTime;
			var waiting = await repository.GetQueryable<ReportRun>(r => r.StatusId == ReportRunStatus.Waiting
					&& (r.NextAttempt == null || r.NextAttempt <= now) && (r.LeaseUntil == null || r.LeaseUntil < now))
				.AsNoTracking().OrderBy(r => r.Id).Take(Batch).Select(r => r.Id).ToListAsync(cancellationToken);
			foreach (var id in waiting)
			{
				if (cancellationToken.IsCancellationRequested) return;
				// A scope per run, so that one run's failed context does not reach the next.
				await StepAsync("a file", (s, token) => MakeFileAsync(s, id, token), cancellationToken);
			}
		}

		private async Task MakeFileAsync(IServiceProvider services, int id, CancellationToken cancellationToken)
		{
			var repository = services.GetRequiredService<IRepository>();
			var now = time.GetUtcNow().UtcDateTime;
			// Whole microseconds, as the database keeps them, so that the claim can be compared later.
			var until = new DateTime((now + Lease).Ticks / 10 * 10, DateTimeKind.Utc);
			// The attempt is counted with the claim, so that a run that brings the server down is not repeated for ever.
			var claimed = await repository.GetQueryable<ReportRun>(r => r.Id == id && r.StatusId == ReportRunStatus.Waiting
					&& (r.NextAttempt == null || r.NextAttempt <= now) && (r.LeaseUntil == null || r.LeaseUntil < now))
				.ExecuteUpdateAsync(set => set.SetProperty(r => r.LeaseUntil, until).SetProperty(r => r.Attempts, r => (short)(r.Attempts + 1)), cancellationToken);
			if (claimed == 0) return;
			var run = await repository.GetQueryable<ReportRun>(r => r.Id == id).AsNoTracking().SingleAsync(cancellationToken);
			if (run.Attempts > ScheduledReportLimits.Retries + 1)
			{
				await FailAsync(repository, run, until, "The report could not be made.", cancellationToken);
				return;
			}

			var files = services.GetRequiredService<IIncidentFileStore>();
			string? stored = null;
			try
			{
				if (!files.Available)
				{
					await RetryAsync(repository, run, until, "File storage is not available.", cancellationToken);
					return;
				}
				// The file holds what the schedule's responsible person sees today.
				var owner = await repository.GetQueryable<ReportSchedule>(s => s.Id == run.ScheduleId && s.CompanyId == run.CompanyId).AsNoTracking()
					.Select(s => (int?)s.ResponsibleUserId).FirstOrDefaultAsync(cancellationToken);
				if (owner is not { } ownerId)
				{
					await FailAsync(repository, run, until, "The report could not be made.", cancellationToken);
					return;
				}
				var reach = await services.GetRequiredService<api_server.OrgAccess.IOrgAccessService>().ReachAsync(run.CompanyId, ownerId, cancellationToken);
				var stamp = reach.Stamp;
				var report = await services.GetRequiredService<IReportCsvService>().BuildAsync(run.CompanyId, ownerId, run.ReportId, run.FromDate, run.ToDate, cancellationToken);
				if (report.Content.LongLength > ScheduledReportLimits.FileBytes)
				{
					await FailAsync(repository, run, until, "The report is larger than 50 MB.", cancellationToken);
					return;
				}
				var name = $"report-{Guid.NewGuid():N}.csv";
				// The store first, then the name.
				await files.WriteAsync(name, report.Content, Stream.Null, ScheduledReportLimits.FileBytes, cancellationToken);
				stored = name;
				var finished = time.GetUtcNow().UtcDateTime;
				var won = await repository.GetQueryable<ReportRun>(r => r.Id == id && r.StatusId == ReportRunStatus.Waiting && r.FileName == null && r.LeaseUntil == until)
					.ExecuteUpdateAsync(set => set.SetProperty(r => r.ReachUnitIds, stamp).SetProperty(r => r.FileName, name).SetProperty(r => r.SizeBytes, report.Content.LongLength)
						.SetProperty(r => r.RowCount, report.Rows).SetProperty(r => r.StatusId, ReportRunStatus.Delivering).SetProperty(r => r.FinishedDate, finished)
						.SetProperty(r => r.LeaseUntil, (DateTime?)null).SetProperty(r => r.NextAttempt, (DateTime?)null).SetProperty(r => r.Problem, (string?)null), cancellationToken);
				if (won == 0) files.Delete(name);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				logger.LogError("Scheduled report run {RunId}: the file failed with {Error}", id, ex.GetType().Name);
				// Without a row that names it the file is of no use. A save whose outcome is unknown keeps it.
				if (stored != null && !await repository.GetQueryable<ReportRun>(r => r.Id == id && r.FileName == stored).AsNoTracking().AnyAsync(cancellationToken))
				{
					files.Delete(stored);
				}
				await RetryAsync(repository, run, until, "The report could not be made.", cancellationToken);
			}
		}

		private async Task RetryAsync(IRepository repository, ReportRun run, DateTime until, string problem, CancellationToken cancellationToken)
		{
			if (run.Attempts > ScheduledReportLimits.Retries)
			{
				await FailAsync(repository, run, until, problem, cancellationToken);
				return;
			}
			var next = time.GetUtcNow().UtcDateTime + ReportDelivery.RetryAfter(run.Attempts);
			await repository.GetQueryable<ReportRun>(r => r.Id == run.Id && r.StatusId == ReportRunStatus.Waiting && r.LeaseUntil == until)
				.ExecuteUpdateAsync(set => set.SetProperty(r => r.NextAttempt, next).SetProperty(r => r.LeaseUntil, (DateTime?)null).SetProperty(r => r.Problem, problem),
					cancellationToken);
		}

		private async Task FailAsync(IRepository repository, ReportRun run, DateTime until, string problem, CancellationToken cancellationToken)
		{
			var now = time.GetUtcNow().UtcDateTime;
			var failed = await repository.GetQueryable<ReportRun>(r => r.Id == run.Id && r.StatusId == ReportRunStatus.Waiting && r.LeaseUntil == until)
				.ExecuteUpdateAsync(set => set.SetProperty(r => r.StatusId, ReportRunStatus.Failed).SetProperty(r => r.Problem, problem)
					.SetProperty(r => r.FinishedDate, now).SetProperty(r => r.LeaseUntil, (DateTime?)null).SetProperty(r => r.NextAttempt, (DateTime?)null), cancellationToken);
			if (failed == 0) return;
			await repository.GetQueryable<ReportRunRecipient>(r => r.RunId == run.Id && r.EmailStatusId == ReportEmailStatus.Waiting)
				.ExecuteUpdateAsync(set => set.SetProperty(r => r.EmailStatusId, ReportEmailStatus.Canceled).SetProperty(r => r.Problem, "There is no report to send."),
					cancellationToken);
		}
	}
}
