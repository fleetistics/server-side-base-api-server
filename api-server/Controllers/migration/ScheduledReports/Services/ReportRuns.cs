using db_model.ScheduledReports;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.ScheduledReports
{
	internal static class ReportRuns
	{
		/// <summary>
		/// Adds a run of a schedule with the people it goes to. The run is saved first because its recipients need its id, so the caller wraps this in a transaction.
		/// </summary>
		public static async Task<ReportRun> AddAsync(IRepository repository, ReportSchedule schedule, DateTime planned, int? requestedByUserId, DateTime now,
			CancellationToken cancellationToken)
		{
			var zone = ReportTimes.Zone(schedule.ZoneId);
			var (from, to) = ReportTimes.Period(schedule.PeriodId, planned, zone);
			var run = new ReportRun
			{
				CompanyId = schedule.CompanyId, ScheduleId = schedule.Id, ReportId = schedule.ReportId, ReportName = ScheduledReportKind.Names[schedule.ReportId - 1],
				Frequency = ReportTimes.Frequency(schedule), PlannedTime = planned, IsManual = requestedByUserId != null, RequestedByUserId = requestedByUserId,
				PeriodId = schedule.PeriodId, FromDate = from, ToDate = to, ZoneId = schedule.ZoneId, StatusId = ReportRunStatus.Waiting, PortalUrl = schedule.PortalUrl,
				CreationDate = now,
			};
			repository.Create(run);
			await repository.SaveAsync(cancellationToken);

			var people = await (from r in repository.GetQueryable<ReportScheduleRecipient>(r => r.ScheduleId == schedule.Id && r.CompanyId == schedule.CompanyId).AsNoTracking()
				join u in repository.GetQueryable<User>().AsNoTracking() on r.UserId equals u.Id
				select new { r.UserId, u.DisplayName }).ToListAsync(cancellationToken);
			foreach (var person in people)
			{
				repository.Create(new ReportRunRecipient
				{
					RunId = run.Id, CompanyId = schedule.CompanyId, UserId = person.UserId, Name = Cut(person.DisplayName), EmailStatusId = ReportEmailStatus.Waiting,
				});
			}
			await repository.SaveAsync(cancellationToken);
			return run;
		}

		/// <summary>A display name has no limit of its own; the column has. A character of two code units is not split.</summary>
		private static string Cut(string name)
		{
			const int max = ScheduledReportLimits.Name;
			return name.Length <= max ? name : name[..(char.IsHighSurrogate(name[max - 1]) ? max - 1 : max)];
		}
	}
}
