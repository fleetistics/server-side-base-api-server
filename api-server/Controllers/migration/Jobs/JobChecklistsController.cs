using api_server.Inventory;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>
	/// The checklists of one job; any signed-in user. They block no step of the job. Errors: 404 <c>JobNotFound</c>, <c>ChecklistNotFound</c>; 409
	/// <c>JobStep</c> (closed or cancelled), <c>ChecklistTicked</c>.
	/// </summary>
	public class JobChecklistsController(IRepository repository, TimeProvider time) : JobsAreaController
	{
		private const string Route = "/api/jobs/{id:int}/checklists";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(JobChecklistsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetJobChecklists([FromRoute] int id, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			var job = await repository.GetQueryable<Job>(j => j.Id == id && j.CompanyId == companyId).AsNoTracking().Select(j => new { j.StepId }).SingleOrDefaultAsync(cancellationToken);
			return job == null ? NoJob() : Ok(await ReadAsync(id, ReadOnly(job.StepId), cancellationToken));
		}

		/// <summary>Adds a manual template to the job. Asking again changes nothing.</summary>
		[HttpPost(Route)]
		[ProducesResponseType(typeof(JobChecklistsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public Task<IActionResult> AddJobChecklist([FromRoute] int id, [FromBody] JobChecklistAddDto body, CancellationToken cancellationToken) =>
			ChangeAsync(id, async () =>
			{
				var companyId = CompanyId;
				var template = await repository.GetQueryable<ChecklistTemplate>(t => t.Id == body.TemplateId && t.CompanyId == companyId && !t.IsArchived
						&& t.AppliesId == ChecklistApplies.Manual)
					.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
				if (template == null) return NoChecklist();
				if (await repository.GetQueryable<JobChecklist>(c => c.JobId == id && c.TemplateId == template.Id).AnyAsync(cancellationToken)) return null;
				repository.Create(JobChecklists.Copy(template, id, UserId, time.GetUtcNow().UtcDateTime));
				return null;
			}, cancellationToken);

		[HttpPut(Route + "/items/{itemId:int}")]
		[ProducesResponseType(typeof(JobChecklistsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public Task<IActionResult> TickJobChecklistItem([FromRoute] int id, [FromRoute] int itemId, [FromBody] JobChecklistTickDto body, CancellationToken cancellationToken) =>
			ChangeAsync(id, async () =>
			{
				var companyId = CompanyId;
				var item = await repository.GetQueryable<JobChecklistItem>(i => i.Id == itemId
						&& repository.GetQueryable<JobChecklist>(c => c.JobId == id && c.CompanyId == companyId).Any(c => c.Id == i.JobChecklistId))
					.AsTracking().SingleOrDefaultAsync(cancellationToken);
				if (item == null) return NoChecklist();
				// The first tick keeps its person and time.
				if (body.Ticked == (item.TickedDate != null)) return null;
				item.TickedByUserId = body.Ticked ? UserId : null;
				item.TickedDate = body.Ticked ? time.GetUtcNow().UtcDateTime : null;
				return null;
			}, cancellationToken);

		[HttpDelete(Route + "/{checklistId:int}")]
		[ProducesResponseType(typeof(JobChecklistsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public Task<IActionResult> RemoveJobChecklist([FromRoute] int id, [FromRoute] int checklistId, CancellationToken cancellationToken) =>
			ChangeAsync(id, async () =>
			{
				var companyId = CompanyId;
				var list = await repository.GetQueryable<JobChecklist>(c => c.Id == checklistId && c.JobId == id && c.CompanyId == companyId)
					.Include(c => c.Items).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if (list == null) return null;
				if (list.Items.Any(i => i.TickedDate != null)) return Fail(StatusCodes.Status409Conflict, "ChecklistTicked", "This checklist has ticked items. Untick them first.");
				foreach (var item in list.Items) repository.Delete(item);
				repository.Delete(list);
				return null;
			}, cancellationToken);

		private static bool ReadOnly(short stepId) => stepId is JobStep.Closed or JobStep.Cancelled;

		private ObjectResult NoJob() => Fail(StatusCodes.Status404NotFound, "JobNotFound", "That job does not exist.");

		private ObjectResult NoChecklist() => Fail(StatusCodes.Status404NotFound, "ChecklistNotFound", "That checklist does not exist.");

		/// <summary>Locks the job row, so the step cannot close under the change; answers with the job's checklists.</summary>
		private async Task<IActionResult> ChangeAsync(int id, Func<Task<IActionResult?>> change, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			var refused = await StockTransactions.RunAsync<IActionResult?>(repository, async () =>
			{
				repository.DbContext.ChangeTracker.Clear();
				await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM job WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var job = await repository.GetQueryable<Job>(j => j.Id == id && j.CompanyId == companyId).AsNoTracking().Select(j => new { j.StepId }).SingleOrDefaultAsync(cancellationToken);
				if (job == null) return (NoJob(), false);
				if (ReadOnly(job.StepId)) return (Fail(StatusCodes.Status409Conflict, "JobStep", "A closed or cancelled job cannot be changed."), false);
				if (await change() is { } no) return (no, false);
				await repository.SaveAsync(cancellationToken);
				return (null, true);
			}, cancellationToken);
			return refused ?? Ok(await ReadAsync(id, false, cancellationToken));
		}

		private async Task<JobChecklistsDto> ReadAsync(int jobId, bool readOnly, CancellationToken cancellationToken)
		{
			var companyId = CompanyId;
			var lists = await repository.GetQueryable<JobChecklist>(c => c.JobId == jobId && c.CompanyId == companyId).Include(c => c.Items).AsNoTracking()
				.OrderBy(c => c.Id).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, lists.SelectMany(l => l.Items).Where(i => i.TickedByUserId != null).Select(i => i.TickedByUserId!.Value).Distinct().ToList(), cancellationToken);
			var has = lists.Select(l => l.TemplateId).ToList();
			var canAdd = readOnly ? [] : await repository.GetQueryable<ChecklistTemplate>(t => t.CompanyId == companyId && !t.IsArchived && t.AppliesId == ChecklistApplies.Manual
					&& !has.Contains(t.Id))
				.AsNoTracking().OrderBy(t => t.Name).ThenBy(t => t.Id).ToListAsync(cancellationToken);
			return new JobChecklistsDto
			{
				IsReadOnly = readOnly,
				Checklists = lists.Select(l => new JobChecklistDto
				{
					Id = l.Id, TemplateId = l.TemplateId, Name = l.Name,
					Items = l.Items.OrderBy(i => i.Position).Select(i => new JobChecklistItemDto
					{
						Id = i.Id, Text = i.Text, IsTicked = i.TickedDate != null,
						TickedBy = i.TickedByUserId is int u ? names.GetValueOrDefault(u) : null,
						TickedDate = i.TickedDate is { } d ? new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)).ToUnixTimeSeconds() : null,
					}).ToList(),
				}).ToList(),
				CanAdd = canAdd.Select(t => new ChecklistTemplateDto { Id = t.Id, Name = t.Name, AppliesId = t.AppliesId, Items = t.Items }).ToList(),
			};
		}
	}
}
