using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>The planned jobs with their step moves and assignee names. Read by Jobs > Progress (one day) and the completion report (a period).</summary>
	public static class JobProgressReader
	{
		public sealed record Loaded(List<Job> Jobs, ILookup<int, StepMove> Moves, Dictionary<int, string?> Names);

		/// <summary>The jobs planned from the first day to the last, both included, cancelled ones left out.</summary>
		public static IQueryable<Job> Planned(IRepository repository, int companyId, DateOnly from, DateOnly to) =>
			repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.PlannedDate >= from && j.PlannedDate <= to && j.StepId != JobStep.Cancelled).AsNoTracking();

		/// <summary>The jobs of <see cref="Planned"/> with their moves and assignee names; by day, then number.</summary>
		public static async Task<Loaded> LoadAsync(IRepository repository, int companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
		{
			var jobs = await Planned(repository, companyId, from, to)
				.OrderBy(j => j.PlannedDate).ThenBy(j => j.Number).ToListAsync(cancellationToken);
			var ids = jobs.Select(j => j.Id).ToList();
			var moves = (await repository.GetQueryable<JobEvent>(e => ids.Contains(e.JobId) && e.TypeId == JobEventType.Step).AsNoTracking().OrderBy(e => e.Id)
				.ToListAsync(cancellationToken)).ToLookup(e => e.JobId, e => new StepMove(e.FromStepId, e.ToStepId, e.Date));
			var names = await JobContacts.NamesAsync(repository, jobs.Where(j => j.AssigneeUserId != null).Select(j => j.AssigneeUserId!.Value).Distinct().ToList(), cancellationToken);
			return new Loaded(jobs, moves, names.ToDictionary(n => n.Key, n => (string?)n.Value));
		}
	}
}
