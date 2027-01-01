using System.Globalization;
using api_server.CompanySettings;
using api_server.Inventory;
using api_server.Training;
using db_model.Jobs;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	public interface IJobTaskService
	{
		Task<JobTaskPageDto> ListAsync(int companyId, string? filter, string? search, int page, CancellationToken cancellationToken);
		Task<JobTaskSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>All tasks of one job.</summary>
		Task<JobResult<List<JobTaskDto>>> OfJobAsync(int companyId, int jobId, CancellationToken cancellationToken);
		Task<OpenJobListDto> OpenJobsAsync(int companyId, string? search, CancellationToken cancellationToken);
		Task<AssetJobListDto> OpenJobsOfAssetAsync(int companyId, int assetId, CancellationToken cancellationToken);
		Task<JobResult<JobTaskDto>> CreateAsync(int companyId, int userId, SaveJobTaskDto request, CancellationToken cancellationToken);
		Task<JobResult<JobTaskDto>> UpdateAsync(int companyId, int id, UpdateJobTaskDto request, CancellationToken cancellationToken);
		Task<JobResult<JobTaskDto>> SetStatusAsync(int companyId, int userId, int id, JobTaskStatusDto request, CancellationToken cancellationToken);
		Task<JobResult<JobTaskDto>> DeleteAsync(int companyId, int id, int version, CancellationToken cancellationToken);
	}

	public sealed class JobTaskService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : IJobTaskService
	{
		private const int PageSize = 50;
		private const int OpenJobsLimit = 20;
		private const int FirstNumber = 401;
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the numbering of job tasks. The second key is the company id.</summary>
		private const int NumberLockClass = 40_001;

		private sealed class Row
		{
			public JobTask Task { get; set; } = default!;
			public Job Job { get; set; } = default!;
		}

		/// <summary>The tasks of the company that are not deleted, each with its job.</summary>
		private IQueryable<Row> Rows(int companyId) =>
			from t in repository.GetQueryable<JobTask>(t => t.CompanyId == companyId && !t.IsDeleted).AsNoTracking()
			join j in repository.GetQueryable<Job>(j => j.CompanyId == companyId).AsNoTracking() on t.JobId equals j.Id
			select new Row { Task = t, Job = j };

		private static IQueryable<Row> Overdue(IQueryable<Row> rows, DateOnly today) =>
			rows.Where(r => r.Task.StatusId != JobTaskStatus.Done && r.Task.DueDate < today);

		/// <summary>Unfinished first, by due date; finished ones after them, last finished first.</summary>
		private static IQueryable<Row> Ordered(IQueryable<Row> rows) =>
			rows.OrderBy(r => r.Task.StatusId == JobTaskStatus.Done)
				.ThenBy(r => r.Task.StatusId == JobTaskStatus.Done ? (DateOnly?)null : r.Task.DueDate)
				.ThenByDescending(r => r.Task.DoneDate)
				.ThenBy(r => r.Task.Number);

		private static int NumberIn(string text, string prefix) =>
			int.TryParse(text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? text[prefix.Length..] : text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

		private static string Like(string text) => "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

		private IQueryable<Row> Matching(IQueryable<Row> rows, string? search)
		{
			if (JobText.Clean(search) is not { } text) return rows;
			var like = Like(text);
			var number = NumberIn(text, "TSK-");
			var jobNumber = NumberIn(text, "JOB-");
			var people = repository.GetQueryable<User>(u => EF.Functions.ILike(EF.Functions.Collate(u.DisplayName!, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(u.FirstName + " " + u.LastName, "default"), like, "\\")).Select(u => (int?)u.Id);
			return rows.Where(r => r.Task.Number == number || r.Job.Number == jobNumber
				|| EF.Functions.ILike(EF.Functions.Collate(r.Task.Title, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.Job.Title, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.Job.ContactName, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.Job.CompanyName!, "default"), like, "\\")
				|| people.Contains(r.Task.AssigneeUserId));
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		private async Task<List<JobTaskDto>> DtosAsync(List<Row> rows, DateOnly today, CancellationToken cancellationToken)
		{
			var users = rows.SelectMany(r => new[] { r.Task.AssigneeUserId, r.Task.DoneByUserId }).OfType<int>().Distinct().ToList();
			var names = await JobContacts.NamesAsync(repository, users, cancellationToken);
			return rows.Select(r => new JobTaskDto
			{
				Id = r.Task.Id, Number = r.Task.Number, Title = r.Task.Title, TypeId = r.Task.TypeId, AssigneeUserId = r.Task.AssigneeUserId,
				AssigneeName = r.Task.AssigneeUserId is int a ? names.GetValueOrDefault(a) : null, DueDate = r.Task.DueDate,
				IsOverdue = r.Task.StatusId != JobTaskStatus.Done && r.Task.DueDate < today, PriorityId = r.Task.PriorityId, StatusId = r.Task.StatusId,
				DoneByName = r.Task.DoneByUserId is int d ? names.GetValueOrDefault(d) : null, DoneDate = r.Task.DoneDate, Version = r.Task.Version,
				JobId = r.Job.Id, JobNumber = r.Job.Number, JobTitle = r.Job.Title, ContactName = r.Job.ContactName, CompanyName = r.Job.CompanyName,
			}).ToList();
		}

		/// <summary>Read after a commit: someone may have deleted the task in that moment.</summary>
		private async Task<JobResult<JobTaskDto>> ReadAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var rows = await Rows(companyId).Where(r => r.Task.Id == id).ToListAsync(cancellationToken);
			if (rows.Count == 0) return JobOutcome.TaskNotFound;
			return new(JobOutcome.Done, (await DtosAsync(rows, await TodayAsync(companyId, cancellationToken), cancellationToken)).Single());
		}

		public async Task<JobTaskPageDto> ListAsync(int companyId, string? filter, string? search, int page, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var rows = Matching(Rows(companyId), search);
			rows = filter switch
			{
				"open" => rows.Where(r => r.Task.StatusId == JobTaskStatus.Open),
				"inprogress" => rows.Where(r => r.Task.StatusId == JobTaskStatus.InProgress),
				"done" => rows.Where(r => r.Task.StatusId == JobTaskStatus.Done),
				"overdue" => Overdue(rows, today),
				_ => rows,
			};
			var found = await Ordered(rows).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			return new JobTaskPageDto
			{
				Items = await DtosAsync(found, today, cancellationToken), TotalMatching = await rows.CountAsync(cancellationToken),
				All = await Rows(companyId).CountAsync(cancellationToken), Page = page, PageSize = PageSize,
			};
		}

		public async Task<JobTaskSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var counts = await Rows(companyId).GroupBy(r => r.Task.StatusId).Select(g => new { StatusId = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			int Of(short status) => counts.FirstOrDefault(c => c.StatusId == status)?.Count ?? 0;
			return new JobTaskSummaryDto
			{
				Open = Of(JobTaskStatus.Open), InProgress = Of(JobTaskStatus.InProgress), Done = Of(JobTaskStatus.Done),
				Overdue = await Overdue(Rows(companyId), today).CountAsync(cancellationToken),
			};
		}

		public async Task<JobResult<List<JobTaskDto>>> OfJobAsync(int companyId, int jobId, CancellationToken cancellationToken)
		{
			if (!await repository.GetQueryable<Job>(j => j.Id == jobId && j.CompanyId == companyId).AnyAsync(cancellationToken)) return JobOutcome.JobNotFound;
			var rows = await Ordered(Rows(companyId).Where(r => r.Task.JobId == jobId)).ToListAsync(cancellationToken);
			return new(JobOutcome.Done, await DtosAsync(rows, await TodayAsync(companyId, cancellationToken), cancellationToken));
		}

		private IQueryable<Job> OpenJobs(int companyId) =>
			repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.StepId != JobStep.Closed && j.StepId != JobStep.Cancelled).AsNoTracking();

		public async Task<OpenJobListDto> OpenJobsAsync(int companyId, string? search, CancellationToken cancellationToken)
		{
			var jobs = OpenJobs(companyId);
			if (JobText.Clean(search) is { } text)
			{
				var like = Like(text);
				var number = NumberIn(text, "JOB-");
				jobs = jobs.Where(j => j.Number == number
					|| EF.Functions.ILike(EF.Functions.Collate(j.Title, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(j.ContactName, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(j.CompanyName!, "default"), like, "\\"));
			}
			var rows = await jobs.OrderByDescending(j => j.Number).Take(OpenJobsLimit + 1)
				.Select(j => new OpenJobDto { Id = j.Id, Number = j.Number, Title = j.Title, ContactName = j.ContactName, CompanyName = j.CompanyName, StepId = j.StepId })
				.ToListAsync(cancellationToken);
			return new OpenJobListDto { Items = rows.Take(OpenJobsLimit).ToList(), HasMore = rows.Count > OpenJobsLimit };
		}

		public async Task<AssetJobListDto> OpenJobsOfAssetAsync(int companyId, int assetId, CancellationToken cancellationToken)
		{
			var jobs = OpenJobs(companyId).Where(j => j.AssetId == assetId);
			var rows = await jobs.OrderByDescending(j => j.Number).Take(10)
				.Select(j => new OpenJobDto { Id = j.Id, Number = j.Number, Title = j.Title, ContactName = j.ContactName, CompanyName = j.CompanyName, StepId = j.StepId })
				.ToListAsync(cancellationToken);
			return new AssetJobListDto { Items = rows, Total = await jobs.CountAsync(cancellationToken) };
		}

		/// <summary>The field errors of a new or edited task; <paramref name="task"/> is null for a new one.</summary>
		private async Task<Dictionary<string, string[]>> CheckAsync(int companyId, JobTask? task, SaveJobTaskDto d, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			var title = JobText.Clean(d.Title);
			if (title == null) Bad("Title", "Enter a title.");
			else if (title.Length > JobLimits.Title) Bad("Title", $"At most {JobLimits.Title} characters.");
			if (d.TypeId is < JobTaskType.Prep or > JobTaskType.Admin) Bad("TypeId", "Choose a type.");
			if (d.PriorityId is < JobTaskPriority.Low or > JobTaskPriority.High) Bad("PriorityId", "Choose a priority.");
			if (d.DueDate == null) Bad("DueDate", "Choose the due date.");
			// A task keeps its job when that is closed later; a new job for it must be open.
			if ((task == null || d.JobId != task.JobId) && !await OpenJobs(companyId).AnyAsync(j => j.Id == d.JobId, cancellationToken))
				Bad("JobId", "Choose a job that is not closed or cancelled.");
			// One who has left stays on the task as long as the person is not changed.
			if (d.AssigneeUserId is int person && person != task?.AssigneeUserId
				&& !(await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).Any(m => m.UserId == person))
				Bad("AssigneeUserId", "Choose an active member of your company.");
			return errors;
		}

		private static void Apply(JobTask task, SaveJobTaskDto d)
		{
			task.JobId = d.JobId;
			task.Title = JobText.Clean(d.Title)!;
			task.TypeId = d.TypeId;
			task.AssigneeUserId = d.AssigneeUserId;
			task.DueDate = d.DueDate!.Value;
			task.PriorityId = d.PriorityId;
		}

		public async Task<JobResult<JobTaskDto>> CreateAsync(int companyId, int userId, SaveJobTaskDto d, CancellationToken cancellationToken)
		{
			var id = 0;
			var result = await StockTransactions.RunAsync<JobResult<JobTaskDto>>(repository, async () =>
			{
				var errors = await CheckAsync(companyId, null, d, cancellationToken);
				if (errors.Count > 0) return (new(JobOutcome.Invalid, Errors: errors), false);
				// One creation at a time per company, so that no number is given twice. Deleted tasks keep theirs.
				await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({NumberLockClass}, {companyId})", cancellationToken);
				var last = await repository.GetQueryable<JobTask>(t => t.CompanyId == companyId).MaxAsync(t => (int?)t.Number, cancellationToken);
				var task = new JobTask
				{
					CompanyId = companyId, Number = last is int n ? n + 1 : FirstNumber, StatusId = JobTaskStatus.Open, CreatedByUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime,
				};
				Apply(task, d);
				repository.Create(task);
				await repository.SaveAsync(cancellationToken);
				id = task.Id;
				return (JobOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == JobOutcome.Done ? await ReadAsync(companyId, id, cancellationToken) : result;
		}

		/// <summary>Locks the task row, checks the version and runs the step, which says whether it changed the task.</summary>
		private async Task<JobResult<JobTaskDto>> ChangeAsync(int companyId, int id, int version, Func<JobTask, Task<(JobResult<JobTaskDto>? Refused, bool Changed)>> step,
			CancellationToken cancellationToken)
		{
			var result = await StockTransactions.RunAsync<JobResult<JobTaskDto>>(repository, async () =>
			{
				await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM job_task WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var task = await repository.GetQueryable<JobTask>(t => t.Id == id && t.CompanyId == companyId && !t.IsDeleted).SingleOrDefaultAsync(cancellationToken);
				if (task == null) return (JobOutcome.TaskNotFound, false);
				if (task.Version != version) return (JobOutcome.TaskChanged, false);
				var (refused, changed) = await step(task);
				if (refused != null) return (refused, false);
				if (changed)
				{
					task.Version++;
					await repository.SaveAsync(cancellationToken);
				}
				return (JobOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == JobOutcome.Done ? await ReadAsync(companyId, id, cancellationToken) : result;
		}

		public Task<JobResult<JobTaskDto>> UpdateAsync(int companyId, int id, UpdateJobTaskDto d, CancellationToken cancellationToken) =>
			ChangeAsync(companyId, id, d.Version, async task =>
			{
				var errors = await CheckAsync(companyId, task, d, cancellationToken);
				if (errors.Count > 0) return (new(JobOutcome.Invalid, Errors: errors), false);
				Apply(task, d);
				return (null, true);
			}, cancellationToken);

		public Task<JobResult<JobTaskDto>> SetStatusAsync(int companyId, int userId, int id, JobTaskStatusDto d, CancellationToken cancellationToken) =>
			ChangeAsync(companyId, id, d.Version, task =>
			{
				if (d.StatusId is < JobTaskStatus.Open or > JobTaskStatus.Done)
					return Task.FromResult<(JobResult<JobTaskDto>?, bool)>((JobResult<JobTaskDto>.Field("StatusId", "Choose a status."), false));
				if (d.StatusId == task.StatusId) return Task.FromResult<(JobResult<JobTaskDto>?, bool)>((null, false));
				task.StatusId = d.StatusId;
				var done = d.StatusId == JobTaskStatus.Done;
				task.DoneByUserId = done ? userId : null;
				task.DoneDate = done ? time.GetUtcNow().UtcDateTime : null;
				return Task.FromResult<(JobResult<JobTaskDto>?, bool)>((null, true));
			}, cancellationToken);

		public async Task<JobResult<JobTaskDto>> DeleteAsync(int companyId, int id, int version, CancellationToken cancellationToken)
		{
			// Read before the step: a deleted task is read by nothing afterwards.
			var rows = await Rows(companyId).Where(r => r.Task.Id == id).ToListAsync(cancellationToken);
			if (rows.Count == 0) return JobOutcome.TaskNotFound;
			var dto = (await DtosAsync(rows, await TodayAsync(companyId, cancellationToken), cancellationToken)).Single();
			return await StockTransactions.RunAsync<JobResult<JobTaskDto>>(repository, async () =>
			{
				await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM job_task WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var task = await repository.GetQueryable<JobTask>(t => t.Id == id && t.CompanyId == companyId && !t.IsDeleted).SingleOrDefaultAsync(cancellationToken);
				if (task == null) return (JobOutcome.TaskNotFound, false);
				if (task.Version != version) return (JobOutcome.TaskChanged, false);
				task.IsDeleted = true;
				task.Version++;
				await repository.SaveAsync(cancellationToken);
				return (new(JobOutcome.Done, dto), true);
			}, cancellationToken);
		}
	}
}
