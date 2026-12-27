using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Inventory;
using api_server.Jobs;
using db_model.Home;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Home
{
	public enum HomeDismissOutcome
	{
		Done,
		/// <summary>An unknown kind, or no such record of the company.</summary>
		NotFound,
		/// <summary>There is no such step for the record in the state the person saw.</summary>
		Changed,
	}

	public interface IHomeStepsService
	{
		Task<HomeStepCountsDto> CountAsync(int companyId, int userId, IReadOnlyCollection<string> kinds, CancellationToken cancellationToken);
		Task<HomeStepPageDto> ListAsync(int companyId, int userId, IReadOnlyCollection<string> kinds, int page, CancellationToken cancellationToken);
		Task<HomeDismissOutcome> DismissAsync(int companyId, int userId, string kind, int recordId, HomeStepStateDto state, CancellationToken cancellationToken);
		/// <summary>Removes the caller's dismissals of the kinds.</summary>
		Task RestoreAsync(int companyId, int userId, IReadOnlyCollection<string> kinds, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The rules of the suggested next steps. A step is read from the records each time; only a dismissal is stored, with the state of the record.
	/// </summary>
	public sealed class HomeStepsService(IRepository repository, IJobRequestService requests, ICompanySettingsService settings, TimeProvider time) : IHomeStepsService
	{
		public const int PageSize = 5;
		/// <summary>Company days on hold before the step shows.</summary>
		private const int HoldDays = 10;
		private static readonly string[] Order = [HomeStepKinds.Assessment, HomeStepKinds.Invoice, HomeStepKinds.Hold];

		private sealed class Candidate
		{
			public int Id { get; set; }
			public int Number { get; set; }
			public string Title { get; set; } = default!;
			public string ContactName { get; set; } = default!;
			public string? CompanyName { get; set; }
			public int Version { get; set; }
			public int InvoiceCount { get; set; }
			/// <summary>What makes a step old: the assessment's day, or when the job was completed or put on hold.</summary>
			public DateOnly? Day { get; set; }
			public DateTime? At { get; set; }
		}

		private IQueryable<JobEvent> Moves(short to) => repository.GetQueryable<JobEvent>(e => e.TypeId == JobEventType.Step && e.ToStepId == to);

		private IQueryable<Candidate> Candidates(string kind, int companyId, HomeDays days)
		{
			switch (kind)
			{
				case HomeStepKinds.Assessment:
					return requests.OverdueAssessments(companyId, days.Today).Select(r => new Candidate
					{
						Id = r.Id, Number = r.Number, Title = r.Title, ContactName = r.ContactName, CompanyName = r.CompanyName, Version = r.Version, InvoiceCount = 0,
						Day = r.AssessmentDate, At = null,
					});
				case HomeStepKinds.Invoice:
				{
					// Void ones included: voiding a draft does not raise the job's version.
					var invoices = JobBilling.Invoices(repository, companyId);
					var completed = Moves(JobStep.Completed);
					return JobAttention.Of(JobAttention.Rows(repository, companyId, days.Today), JobAttention.Invoice).Select(r => new Candidate
					{
						Id = r.Job.Id, Number = r.Job.Number, Title = r.Job.Title, ContactName = r.Job.ContactName, CompanyName = r.Job.CompanyName, Version = r.Job.Version,
						InvoiceCount = invoices.Count(d => d.SourceId == r.Job.Id), Day = null,
						At = completed.Where(e => e.JobId == r.Job.Id).Max(e => (DateTime?)e.Date) ?? r.Job.CreationDate,
					});
				}
				default:
				{
					var held = Moves(JobStep.OnHold);
					// Ten or more company days old: before the start of the ninth day back.
					var before = days.StartOf(days.Today.AddDays(1 - HoldDays));
					return repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.StepId == JobStep.OnHold).AsNoTracking().Select(j => new Candidate
					{
						Id = j.Id, Number = j.Number, Title = j.Title, ContactName = j.ContactName, CompanyName = j.CompanyName, Version = j.Version, InvoiceCount = 0,
						Day = null, At = held.Where(e => e.JobId == j.Id).Max(e => (DateTime?)e.Date),
					}).Where(c => c.At != null && c.At < before);
				}
			}
		}

		private IQueryable<HomeStepDismissal> Dismissals(int companyId, int userId) =>
			repository.GetQueryable<HomeStepDismissal>(d => d.CompanyId == companyId && d.UserId == userId);

		private IQueryable<Candidate> Shown(IQueryable<Candidate> candidates, string kind, int companyId, int userId)
		{
			var dismissed = Dismissals(companyId, userId).Where(d => d.Kind == kind);
			return candidates.Where(c => !dismissed.Any(d => d.RecordId == c.Id && d.RecordVersion == c.Version && d.InvoiceCount == c.InvoiceCount));
		}

		/// <summary>The steps of each kind asked for, in the order they show; unknown kinds are ignored.</summary>
		private async Task<(List<(string Kind, IQueryable<Candidate> Rows, int Count)> Kinds, HomeStepCountsDto Counts)> CountKindsAsync(int companyId, int userId,
			IReadOnlyCollection<string> kinds, HomeDays days, CancellationToken cancellationToken)
		{
			var result = new List<(string, IQueryable<Candidate>, int)>();
			var counts = new HomeStepCountsDto();
			foreach (var kind in Order.Where(kinds.Contains))
			{
				var all = Candidates(kind, companyId, days);
				var shown = Shown(all, kind, companyId, userId);
				var count = await shown.CountAsync(cancellationToken);
				result.Add((kind, shown, count));
				counts.Total += count;
				counts.Dismissed += await all.CountAsync(cancellationToken) - count;
			}
			return (result, counts);
		}

		public async Task<HomeStepCountsDto> CountAsync(int companyId, int userId, IReadOnlyCollection<string> kinds, CancellationToken cancellationToken) =>
			(await CountKindsAsync(companyId, userId, kinds, await HomeDays.ReadAsync(settings, time, companyId, cancellationToken), cancellationToken)).Counts;

		public async Task<HomeStepPageDto> ListAsync(int companyId, int userId, IReadOnlyCollection<string> kinds, int page, CancellationToken cancellationToken)
		{
			var days = await HomeDays.ReadAsync(settings, time, companyId, cancellationToken);
			var (lists, counts) = await CountKindsAsync(companyId, userId, kinds, days, cancellationToken);
			page = Math.Clamp(page, 1, 10_000);
			var skip = (page - 1) * PageSize;
			var items = new List<HomeStepDto>();
			foreach (var (kind, rows, count) in lists)
			{
				if (items.Count == PageSize) break;
				if (skip >= count) { skip -= count; continue; }
				// Oldest first.
				var ordered = kind == HomeStepKinds.Assessment ? rows.OrderBy(c => c.Day).ThenBy(c => c.Id) : rows.OrderBy(c => c.At).ThenBy(c => c.Id);
				var found = await ordered.Skip(skip).Take(PageSize - items.Count).ToListAsync(cancellationToken);
				skip = 0;
				items.AddRange(found.Select(c => new HomeStepDto
				{
					Kind = kind, RecordId = c.Id, Number = c.Number, Title = c.Title, Customer = c.CompanyName ?? c.ContactName, Version = c.Version, InvoiceCount = c.InvoiceCount,
					Days = kind == HomeStepKinds.Hold ? days.Today.DayNumber - days.DayOf(c.At!.Value).DayNumber : null,
				}));
			}
			return new HomeStepPageDto { Items = items, Total = counts.Total, Dismissed = counts.Dismissed, Page = page, PageSize = PageSize };
		}

		public async Task<HomeDismissOutcome> DismissAsync(int companyId, int userId, string kind, int recordId, HomeStepStateDto state, CancellationToken cancellationToken)
		{
			if (!Order.Contains(kind)) return HomeDismissOutcome.NotFound;
			var found = kind == HomeStepKinds.Assessment
				? await repository.GetQueryable<JobRequest>(r => r.Id == recordId && r.CompanyId == companyId && !r.IsDeleted).AnyAsync(cancellationToken)
				: await repository.GetQueryable<Job>(j => j.Id == recordId && j.CompanyId == companyId).AnyAsync(cancellationToken);
			if (!found) return HomeDismissOutcome.NotFound;

			var days = await HomeDays.ReadAsync(settings, time, companyId, cancellationToken);
			var version = state.Version;
			var invoiceCount = kind == HomeStepKinds.Invoice ? state.InvoiceCount : 0;
			if (!await Candidates(kind, companyId, days).AnyAsync(c => c.Id == recordId && c.Version == version && c.InvoiceCount == invoiceCount, cancellationToken))
				return HomeDismissOutcome.Changed;

			var now = days.Now;
			await StockTransactions.RunAsync(repository, async () =>
			{
				await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO home_step_dismissal (""CompanyId"", ""UserId"", ""Kind"", ""RecordId"", ""RecordVersion"", ""InvoiceCount"", ""CreationDate"", ""LatestUpdate"")
VALUES ({companyId}, {userId}, {kind}, {recordId}, {version}, {invoiceCount}, {now}, {now})
ON CONFLICT (""CompanyId"", ""UserId"", ""Kind"", ""RecordId"") DO UPDATE SET ""RecordVersion"" = EXCLUDED.""RecordVersion"", ""InvoiceCount"" = EXCLUDED.""InvoiceCount"", ""LatestUpdate"" = EXCLUDED.""LatestUpdate""", cancellationToken);
				await RemoveStaleAsync(companyId, userId, cancellationToken);
				return (true, true);
			}, cancellationToken);
			return HomeDismissOutcome.Done;
		}

		/// <summary>Drops the caller's dismissals whose record is gone or no longer in the state they were made for, so the table stays small.</summary>
		private async Task RemoveStaleAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var liveRequests = repository.GetQueryable<JobRequest>(r => r.CompanyId == companyId && !r.IsDeleted);
			var jobs = repository.GetQueryable<Job>(j => j.CompanyId == companyId);
			var invoices = JobBilling.Invoices(repository, companyId);
			await Dismissals(companyId, userId)
				.Where(d => d.Kind == HomeStepKinds.Assessment && !liveRequests.Any(r => r.Id == d.RecordId && r.Version == d.RecordVersion))
				.ExecuteDeleteAsync(cancellationToken);
			await Dismissals(companyId, userId)
				.Where(d => d.Kind != HomeStepKinds.Assessment && (!jobs.Any(j => j.Id == d.RecordId && j.Version == d.RecordVersion)
					|| (d.Kind == HomeStepKinds.Invoice && invoices.Count(i => i.SourceId == d.RecordId) != d.InvoiceCount)))
				.ExecuteDeleteAsync(cancellationToken);
		}

		public Task RestoreAsync(int companyId, int userId, IReadOnlyCollection<string> kinds, CancellationToken cancellationToken)
		{
			var list = Order.Where(kinds.Contains).ToList();
			return Dismissals(companyId, userId).Where(d => list.Contains(d.Kind)).ExecuteDeleteAsync(cancellationToken);
		}
	}
}
