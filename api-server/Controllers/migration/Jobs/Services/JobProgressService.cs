using api_server.CompanySettings;
using api_server.ScheduledReports;
using db_model.Assets;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	public interface IJobProgressService
	{
		/// <summary>All jobs planned for the day, cancelled ones left out. Without a day the company's today.</summary>
		Task<JobProgressDto> GetAsync(int companyId, DateOnly? date, CancellationToken cancellationToken);
	}

	public sealed class JobProgressService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : IJobProgressService
	{
		// Far enough for any plan, and no date arithmetic overflows.
		private static readonly DateOnly First = new(2000, 1, 1), Last = new(2100, 12, 31);

		public async Task<JobProgressDto> GetAsync(int companyId, DateOnly? date, CancellationToken cancellationToken)
		{
			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var zone = ReportTimes.Zone(zoneId);
			var now = time.GetUtcNow().UtcDateTime;
			var today = DateOnly.FromDateTime(ReportTimes.LocalOf(now, zone));
			var day = date is not { } asked ? today : asked < First ? First : asked > Last ? Last : asked;
			var midnight = day.ToDateTime(TimeOnly.MinValue);
			int Wall(DateTime utc) => (int)(ReportTimes.LocalOf(utc, zone) - midnight).TotalMinutes;
			int? WallOf(DateTime? utc) => utc == null ? null : Wall(utc.Value);

			var jobs = await repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.PlannedDate == day && j.StepId != JobStep.Cancelled).AsNoTracking()
				.OrderBy(j => j.Number).ToListAsync(cancellationToken);
			var ids = jobs.Select(j => j.Id).ToList();
			var moves = (await repository.GetQueryable<JobEvent>(e => ids.Contains(e.JobId) && e.TypeId == JobEventType.Step).AsNoTracking().OrderBy(e => e.Id)
				.ToListAsync(cancellationToken)).ToLookup(e => e.JobId, e => new StepMove(e.FromStepId, e.ToStepId, e.Date));
			var names = await JobContacts.NamesAsync(repository, jobs.Where(j => j.AssigneeUserId != null).Select(j => j.AssigneeUserId!.Value).Distinct().ToList(), cancellationToken);
			var assetIds = jobs.Where(j => j.AssetId != null).Select(j => j.AssetId!.Value).Distinct().ToList();
			var assets = await repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && assetIds.Contains(a.Id)).AsNoTracking()
				.ToDictionaryAsync(a => a.Id, a => a.AssetCode, cancellationToken);

			return new JobProgressDto
			{
				Date = day, Today = today, NowMinute = day == today ? Wall(now) : null,
				Jobs = jobs.Select(j =>
				{
					var planned = j.PlannedTime is { } at ? ReportTimes.ToUtc(day, at, zone) : (DateTime?)null;
					var p = JobProgress.Evaluate(j.StepId, planned, j.DurationMinutes, moves[j.Id], now);
					return new JobProgressRowDto
					{
						Id = j.Id, Number = j.Number, KindId = j.KindId, StepId = j.StepId, Title = j.Title, ContactName = j.ContactName, CompanyName = j.CompanyName,
						Item = j.Item ?? (j.AssetId is int asset ? assets.GetValueOrDefault(asset) : null),
						AssigneeUserId = j.AssigneeUserId, AssigneeName = j.AssigneeUserId is int user ? names.GetValueOrDefault(user) : null,
						Status = p.Status, Tone = p.Tone, Phase = p.Phase, VarianceMinutes = p.VarianceMinutes,
						PlannedStart = WallOf(p.PlannedStart), PlannedEnd = WallOf(p.PlannedEnd), ActualStart = WallOf(p.ActualStart), ActualEnd = WallOf(p.ActualEnd),
						ExpectedEnd = WallOf(p.ExpectedEnd),
					};
				}).ToList(),
			};
		}
	}
}
