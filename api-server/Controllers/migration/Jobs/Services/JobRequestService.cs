using System.Globalization;
using api_server.CompanySettings;
using api_server.Inventory;
using api_server.Training;
using db_model.Contacts;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	public interface IJobRequestService
	{
		Task<JobRequestPageDto> ListAsync(int companyId, string? status, string? search, int page, CancellationToken cancellationToken);
		Task<JobRequestSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>The first open requests for Home: overdue, then new, then the others; each in the page's order.</summary>
		Task<List<JobRequestRowDto>> FirstAsync(int companyId, int count, CancellationToken cancellationToken);
		/// <summary>The requests of status Overdue, by the page's status rule.</summary>
		IQueryable<JobRequest> OverdueAssessments(int companyId, DateOnly today);
		Task<JobResult<JobRequestDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<JobResult<CreatedJobRecordDto>> CreateAsync(int companyId, int userId, SaveJobRequestDto request, CancellationToken cancellationToken);
		Task<JobResult<JobRequestDto>> UpdateAsync(int companyId, int userId, int id, UpdateJobRequestDto request, CancellationToken cancellationToken);
		Task<JobResult<JobRequestDto>> ScheduleAsync(int companyId, int userId, int id, ScheduleAssessmentDto request, CancellationToken cancellationToken);
		Task<JobResult<JobRequestDto>> AssessedAsync(int companyId, int userId, int id, AssessmentDoneDto request, CancellationToken cancellationToken);
		Task<JobResult<JobRequestDto>> ArchiveAsync(int companyId, int userId, int id, int version, bool archive, CancellationToken cancellationToken);
		Task<JobResult<bool>> DeleteAsync(int companyId, int userId, int id, int version, CancellationToken cancellationToken);
		Task<JobResult<CreatedJobRecordDto>> ConvertAsync(int companyId, int userId, int id, ConvertJobRequestDto request, CancellationToken cancellationToken);
		/// <summary>The addresses of the company of a contact the user may choose; none for a person without a company.</summary>
		Task<List<JobSiteDto>> SitesAsync(int companyId, int userId, int contactUserId, CancellationToken cancellationToken);
	}

	public sealed class JobRequestService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : IJobRequestService
	{
		public const int PageSize = 50;
		private const short New = 1, Scheduled = 2, Overdue = 3, Assessed = 4, Converted = 5, Archived = 6;

		private sealed class Row
		{
			public JobRequest Request { get; set; } = default!;
			public short Status { get; set; }
		}

		private IQueryable<JobRequest> Requests(int companyId) => repository.GetQueryable<JobRequest>(r => r.CompanyId == companyId && !r.IsDeleted).AsNoTracking();

		/// <summary>The one place of the status rule, in the design's order; list, counts and window use it.</summary>
		private IQueryable<Row> Rows(int companyId, DateOnly today)
		{
			var jobs = repository.GetQueryable<Job>(j => j.CompanyId == companyId);
			var quoted = repository.GetQueryable<JobQuoteInfo>();
			return Requests(companyId).Select(r => new Row
			{
				Request = r,
				Status = r.IsArchived ? Archived
					: jobs.Any(j => j.RequestId == r.Id) || quoted.Any(q => q.RequestId == r.Id) ? Converted
					: r.AssessmentDone ? Assessed
					: r.AssessmentDate != null && r.AssessmentDate < today ? Overdue
					: r.AssessmentDate != null ? Scheduled
					: New,
			});
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		private static IQueryable<Row> OfStatus(IQueryable<Row> rows, string? status) => status switch
		{
			"new" => rows.Where(r => r.Status == New),
			"assessment" => rows.Where(r => r.Status == Scheduled),
			"overdue" => rows.Where(r => r.Status == Overdue),
			"assessed" => rows.Where(r => r.Status == Assessed),
			"converted" => rows.Where(r => r.Status == Converted),
			"archived" => rows.Where(r => r.Status == Archived),
			_ => rows.Where(r => r.Status <= Assessed),
		};

		private static IQueryable<Row> Matching(IQueryable<Row> rows, string? search)
		{
			if (JobText.Clean(search) is not { } text) return rows;
			var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
			// "RQ-1001" or "1001" also finds the number.
			var digits = text.StartsWith("RQ-", StringComparison.OrdinalIgnoreCase) ? text[3..] : text;
			var number = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
			return rows.Where(r => r.Request.Number == number || EF.Functions.ILike(r.Request.Title, like, "\\") || EF.Functions.ILike(r.Request.ContactName, like, "\\")
				|| (r.Request.CompanyName != null && EF.Functions.ILike(r.Request.CompanyName, like, "\\")) || (r.Request.Notes != null && EF.Functions.ILike(r.Request.Notes, like, "\\")));
		}

		public async Task<JobRequestPageDto> ListAsync(int companyId, string? status, string? search, int page, CancellationToken cancellationToken)
		{
			var rows = Matching(OfStatus(Rows(companyId, await TodayAsync(companyId, cancellationToken)), status), search);
			var found = await rows.OrderByDescending(r => r.Request.ReceivedDate).ThenByDescending(r => r.Request.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			return new JobRequestPageDto
			{
				Items = await ToRowsAsync(companyId, found, cancellationToken),
				Total = await rows.CountAsync(cancellationToken),
				All = await Requests(companyId).CountAsync(cancellationToken),
			};
		}

		public async Task<List<JobRequestRowDto>> FirstAsync(int companyId, int count, CancellationToken cancellationToken)
		{
			var found = await OfStatus(Rows(companyId, await TodayAsync(companyId, cancellationToken)), null)
				.OrderBy(r => r.Status == Overdue ? 0 : r.Status == New ? 1 : 2).ThenByDescending(r => r.Request.ReceivedDate).ThenByDescending(r => r.Request.Id)
				.Take(count).ToListAsync(cancellationToken);
			return await ToRowsAsync(companyId, found, cancellationToken);
		}

		public IQueryable<JobRequest> OverdueAssessments(int companyId, DateOnly today) => Rows(companyId, today).Where(r => r.Status == Overdue).Select(r => r.Request);

		private async Task<List<JobRequestRowDto>> ToRowsAsync(int companyId, List<Row> found, CancellationToken cancellationToken)
		{
			var ids = found.Select(r => r.Request.Id).ToList();
			var jobs = await repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.RequestId != null && ids.Contains(j.RequestId.Value)).AsNoTracking()
				.Select(j => new { j.Id, j.Number, RequestId = j.RequestId!.Value }).ToDictionaryAsync(j => j.RequestId, cancellationToken);
			var quotes = await JobQuoteLinks.NewestOfRequestsAsync(repository, companyId, ids, cancellationToken);
			var names = await JobContacts.NamesAsync(repository, found.Where(r => r.Request.AssessmentUserId != null).Select(r => r.Request.AssessmentUserId!.Value), cancellationToken);
			return found.Select(row =>
				{
					var r = row.Request;
					var job = jobs.GetValueOrDefault(r.Id);
					return new JobRequestRowDto
					{
						Id = r.Id, Number = r.Number, Title = r.Title, ContactName = r.ContactName, CompanyName = r.CompanyName, ReceivedDate = r.ReceivedDate,
						AssessmentDate = r.AssessmentDate, AssessmentTime = r.AssessmentTime, AssessorName = r.AssessmentUserId is int u ? names.GetValueOrDefault(u) : null,
						AssessmentDone = r.AssessmentDone, StatusId = row.Status, JobId = job?.Id, JobNumber = job?.Number,
						QuoteId = quotes.GetValueOrDefault(r.Id)?.Id, QuoteNumber = quotes.GetValueOrDefault(r.Id)?.Number,
					};
				}).ToList();
		}

		public async Task<JobRequestSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken)
		{
			var statuses = await Rows(companyId, await TodayAsync(companyId, cancellationToken)).Select(r => r.Status).ToListAsync(cancellationToken);
			int Of(short status) => statuses.Count(s => s == status);
			return new JobRequestSummaryDto
			{
				Open = Of(New) + Of(Scheduled) + Of(Overdue) + Of(Assessed), New = Of(New), Scheduled = Of(Scheduled), Overdue = Of(Overdue), Assessed = Of(Assessed),
				Converted = Of(Converted), Archived = Of(Archived),
			};
		}

		public async Task<JobResult<JobRequestDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var row = await Rows(companyId, await TodayAsync(companyId, cancellationToken)).Where(r => r.Request.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return JobOutcome.RequestNotFound;
			var r = row.Request;
			var job = await repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.RequestId == id).AsNoTracking().Select(j => new { j.Id, j.Number }).SingleOrDefaultAsync(cancellationToken);
			var quote = (await JobQuoteLinks.NewestOfRequestsAsync(repository, companyId, [id], cancellationToken)).GetValueOrDefault(id);
			var events = await repository.GetQueryable<JobRequestEvent>(e => e.RequestId == id).AsNoTracking().OrderBy(e => e.Id).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, events.Select(e => e.UserId).Concat(r.AssessmentUserId is int assessor ? [assessor] : Array.Empty<int>()), cancellationToken);
			var (phone, email) = await JobContacts.ReachAsync(repository, companyId, userId, r.ContactUserId, cancellationToken);
			return new(JobOutcome.Done, new JobRequestDto
			{
				Id = r.Id, Number = r.Number, Title = r.Title, KindId = r.ContactCompanyId == companyId ? JobKind.CompanyTask : JobKind.Customer,
				ContactUserId = r.ContactUserId, ContactName = r.ContactName, CompanyName = r.CompanyName, Phone = phone, Email = email,
				SiteLabel = r.SiteLabel, Street = r.Street, City = r.City, State = r.State, Zip = r.Zip, Item = r.Item, Notes = r.Notes, SourceId = r.SourceId,
				ReceivedDate = r.ReceivedDate, AssessmentDate = r.AssessmentDate, AssessmentTime = r.AssessmentTime, AssessmentUserId = r.AssessmentUserId,
				AssessorName = r.AssessmentUserId is int u ? names.GetValueOrDefault(u) : null, AssessmentDone = r.AssessmentDone, AssessmentDoneDate = r.AssessmentDoneDate,
				Findings = r.Findings, StatusId = row.Status, JobId = job?.Id, JobNumber = job?.Number, QuoteId = quote?.Id, QuoteNumber = quote?.Number, Version = r.Version,
				History = events.Select(e => new JobHistoryDto { TypeId = e.TypeId, Date = e.Date, By = names.GetValueOrDefault(e.UserId), Note = e.Note }).ToList(),
			});
		}

		/// <summary>Checks the fields and puts them on the request. A contact that is not changed stays as it was copied.</summary>
		private async Task<Dictionary<string, string[]>> ApplyAsync(JobRequest request, int userId, SaveJobRequestDto d, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			string? Text(string field, string? value, int length)
			{
				var text = JobText.Clean(value);
				if (text?.Length > length) Bad(field, $"At most {length:N0} characters.");
				return text;
			}

			var title = Text("Title", d.Title, JobLimits.Title);
			if (title == null) Bad("Title", "Say what they need.");
			var notes = Text("Notes", d.Notes, JobLimits.Notes);
			var item = Text("Item", d.Item, JobLimits.Item);
			var label = Text("Site", d.Site?.Label, JobLimits.SiteLabel);
			var street = Text("Site", d.Site?.Street, JobLimits.Street);
			var city = Text("Site", d.Site?.City, JobLimits.City);
			var state = Text("Site", d.Site?.State, JobLimits.State);
			var zip = Text("Site", d.Site?.Zip, JobLimits.Zip);
			if (request.ContactUserId != d.ContactUserId)
			{
				var contact = await JobContacts.FindAsync(repository, request.CompanyId, userId, d.ContactUserId, cancellationToken);
				if (contact == null) Bad("ContactUserId", "Choose a person from your contacts or your company.");
				else
				{
					request.ContactUserId = contact.UserId;
					request.ContactName = JobText.Cut(contact.Name, JobLimits.Name)!;
					request.ContactCompanyId = contact.CompanyId;
					request.CompanyName = JobText.Cut(contact.CompanyName, JobLimits.Name);
				}
			}
			if (errors.Count > 0) return errors;
			request.Title = title!;
			request.Notes = notes;
			request.Item = item;
			request.SiteLabel = label;
			request.Street = street;
			request.City = city;
			request.State = state;
			request.Zip = zip;
			return errors;
		}

		private void Record(int requestId, short typeId, int userId, string? note = null) =>
			repository.Create(new JobRequestEvent { RequestId = requestId, TypeId = typeId, UserId = userId, Date = time.GetUtcNow().UtcDateTime, Note = JobText.Cut(note, JobLimits.Note) });

		public async Task<JobResult<CreatedJobRecordDto>> CreateAsync(int companyId, int userId, SaveJobRequestDto request, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			return await StockTransactions.RunAsync<JobResult<CreatedJobRecordDto>>(repository, async () =>
			{
				var record = new JobRequest
				{
					CompanyId = companyId, SourceId = JobRequestSource.Portal, ReceivedDate = today, CreatedByUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime,
				};
				var errors = await ApplyAsync(record, userId, request, cancellationToken);
				if (errors.Count > 0) return (new JobResult<CreatedJobRecordDto>(JobOutcome.Invalid, Errors: errors), false);
				record.Number = await JobNumbers.NextAsync(repository, companyId, JobCounterKind.Request, cancellationToken);
				repository.Create(record);
				await repository.SaveAsync(cancellationToken);
				Record(record.Id, JobRequestEventType.Created, userId);
				await repository.SaveAsync(cancellationToken);
				return (new JobResult<CreatedJobRecordDto>(JobOutcome.Done, new CreatedJobRecordDto { Id = record.Id, Number = record.Number }), true);
			}, cancellationToken);
		}

		/// <summary>Locks the request row and returns it tracked, or null when the company has no such request.</summary>
		private async Task<JobRequest?> LockAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM job_request WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await repository.GetQueryable<JobRequest>(r => r.Id == id && r.CompanyId == companyId && !r.IsDeleted).SingleOrDefaultAsync(cancellationToken);
		}

		private Task<int?> JobIdAsync(int companyId, int requestId, CancellationToken cancellationToken) =>
			repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.RequestId == requestId).Select(j => (int?)j.Id).SingleOrDefaultAsync(cancellationToken);

		private Task<bool> HasQuoteAsync(int requestId, CancellationToken cancellationToken) =>
			repository.GetQueryable<JobQuoteInfo>(q => q.RequestId == requestId).AnyAsync(cancellationToken);

		/// <summary>The checks every step starts with. An archived request allows only what <paramref name="archivedToo"/> says.</summary>
		private async Task<(JobRequest? Request, JobOutcome Refusal)> OpenAsync(int companyId, int id, int version, bool archivedToo, CancellationToken cancellationToken)
		{
			var request = await LockAsync(companyId, id, cancellationToken);
			if (request == null) return (null, JobOutcome.RequestNotFound);
			if (await JobIdAsync(companyId, id, cancellationToken) != null || await HasQuoteAsync(id, cancellationToken)) return (null, JobOutcome.RequestConverted);
			if (request.Version != version) return (null, JobOutcome.RequestChanged);
			if (request.IsArchived && !archivedToo) return (null, JobOutcome.RequestArchived);
			return (request, JobOutcome.Done);
		}

		private async Task<JobResult<JobRequestDto>> StepAsync(int companyId, int userId, int id, int version, bool archivedToo, Func<JobRequest, Task<JobResult<JobRequestDto>?>> step,
			CancellationToken cancellationToken)
		{
			var result = await StockTransactions.RunAsync<JobResult<JobRequestDto>>(repository, async () =>
			{
				var (request, refusal) = await OpenAsync(companyId, id, version, archivedToo, cancellationToken);
				if (request == null) return (refusal, false);
				if (await step(request) is { } refused) return (refused, false);
				request.Version++;
				await repository.SaveAsync(cancellationToken);
				return (JobOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == JobOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		public Task<JobResult<JobRequestDto>> UpdateAsync(int companyId, int userId, int id, UpdateJobRequestDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, false, async record =>
			{
				var errors = await ApplyAsync(record, userId, request, cancellationToken);
				if (errors.Count > 0) return new(JobOutcome.Invalid, Errors: errors);
				Record(id, JobRequestEventType.Edited, userId);
				return null;
			}, cancellationToken);

		public Task<JobResult<JobRequestDto>> ScheduleAsync(int companyId, int userId, int id, ScheduleAssessmentDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, false, async record =>
			{
				if (record.AssessmentDone) return new(JobOutcome.RequestStatus, Message: "This request is already assessed.");
				if (request.Date == null) return JobResult<JobRequestDto>.Field("Date", "Choose the day.");
				if (request.Time == null) return JobResult<JobRequestDto>.Field("Time", "Choose the time.");
				string? who = null;
				if (request.UserId is int person)
				{
					var member = (await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).FirstOrDefault(m => m.UserId == person);
					if (member == null && person != record.AssessmentUserId) return JobResult<JobRequestDto>.Field("UserId", "Choose an active member of your company.");
					who = member?.Name;
				}
				var type = record.AssessmentDate == null ? JobRequestEventType.AssessmentScheduled : JobRequestEventType.AssessmentRescheduled;
				record.AssessmentDate = request.Date;
				record.AssessmentTime = request.Time;
				record.AssessmentUserId = request.UserId;
				Record(id, type, userId, string.Create(CultureInfo.InvariantCulture, $"{request.Date:yyyy-MM-dd} {request.Time:HH:mm}{(who == null ? "" : " · " + who)}"));
				return null;
			}, cancellationToken);

		public Task<JobResult<JobRequestDto>> AssessedAsync(int companyId, int userId, int id, AssessmentDoneDto request, CancellationToken cancellationToken)
		{
			var findings = JobText.Clean(request.Findings);
			if (findings?.Length > JobLimits.Findings) return Task.FromResult(JobResult<JobRequestDto>.Field("Findings", $"At most {JobLimits.Findings:N0} characters."));
			return StepAsync(companyId, userId, id, request.Version, false, async record =>
			{
				if (record.AssessmentDone) return new(JobOutcome.RequestStatus, Message: "This request is already assessed.");
				if (record.AssessmentDate == null) return new(JobOutcome.RequestStatus, Message: "No assessment is scheduled.");
				record.AssessmentDone = true;
				record.AssessmentDoneDate = await TodayAsync(companyId, cancellationToken);
				record.Findings = findings;
				Record(id, JobRequestEventType.AssessmentDone, userId);
				return null;
			}, cancellationToken);
		}

		public Task<JobResult<JobRequestDto>> ArchiveAsync(int companyId, int userId, int id, int version, bool archive, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, version, true, record =>
			{
				if (record.IsArchived == archive)
					return Task.FromResult<JobResult<JobRequestDto>?>(new(JobOutcome.RequestStatus, Message: archive ? "This request is already archived." : "This request is not archived."));
				record.IsArchived = archive;
				Record(id, archive ? JobRequestEventType.Archived : JobRequestEventType.Unarchived, userId);
				return Task.FromResult<JobResult<JobRequestDto>?>(null);
			}, cancellationToken);

		public Task<JobResult<bool>> DeleteAsync(int companyId, int userId, int id, int version, CancellationToken cancellationToken) =>
			StockTransactions.RunAsync<JobResult<bool>>(repository, async () =>
			{
				var (request, refusal) = await OpenAsync(companyId, id, version, true, cancellationToken);
				if (request == null) return (refusal, false);
				request.IsDeleted = true;
				request.Version++;
				Record(id, JobRequestEventType.Deleted, userId);
				await repository.SaveAsync(cancellationToken);
				return (new JobResult<bool>(JobOutcome.Done, true), true);
			}, cancellationToken);

		public async Task<JobResult<CreatedJobRecordDto>> ConvertAsync(int companyId, int userId, int id, ConvertJobRequestDto request, CancellationToken cancellationToken) =>
			await StockTransactions.RunAsync<JobResult<CreatedJobRecordDto>>(repository, async () =>
			{
				// The lock makes the second of two users wait and then find the job.
				var record = await LockAsync(companyId, id, cancellationToken);
				if (record == null) return (JobOutcome.RequestNotFound, false);
				if (await JobIdAsync(companyId, id, cancellationToken) is int existing)
					return (new JobResult<CreatedJobRecordDto>(JobOutcome.RequestConverted, new CreatedJobRecordDto { Id = existing }), false);
				// A quoted request becomes a job only through its quote.
				if (await HasQuoteAsync(id, cancellationToken)) return (new JobResult<CreatedJobRecordDto>(JobOutcome.RequestConverted, Message: "This request has a quote. Accept the quote to make the job."), false);
				if (record.Version != request.Version) return (JobOutcome.RequestChanged, false);
				if (record.IsArchived) return (JobOutcome.RequestArchived, false);

				var kind = record.ContactCompanyId == companyId ? JobKind.CompanyTask : JobKind.Customer;
				var assignee = record.AssessmentUserId;
				if (kind == JobKind.CompanyTask)
				{
					if (await JobSchedule.RefusedAsync(repository, companyId, request.PlannedDate, request.PlannedTime, request.AssigneeUserId, record.AssessmentUserId, cancellationToken)
						is var (field, message))
						return (JobResult<CreatedJobRecordDto>.Field(field, message), false);
					assignee = request.AssigneeUserId;
				}
				var findings = record.Findings == null ? null : "Assessment findings: " + record.Findings;
				var scope = string.Join("\n\n", new[] { record.Notes, findings }.Where(part => part != null));
				var now = time.GetUtcNow().UtcDateTime;
				var job = new Job
				{
					CompanyId = companyId, Number = await JobNumbers.NextAsync(repository, companyId, JobCounterKind.Job, cancellationToken), KindId = kind,
					StepId = kind == JobKind.CompanyTask ? JobStep.Scheduled : JobStep.Approved,
					Title = record.Title, ContactUserId = record.ContactUserId, ContactName = record.ContactName, ContactCompanyId = record.ContactCompanyId, CompanyName = record.CompanyName,
					SiteLabel = record.SiteLabel, Street = record.Street, City = record.City, State = record.State, Zip = record.Zip, Item = record.Item,
					Scope = JobText.Cut(JobText.Clean(scope), JobLimits.Scope), AssigneeUserId = assignee,
					PlannedDate = kind == JobKind.CompanyTask ? request.PlannedDate : null, PlannedTime = kind == JobKind.CompanyTask ? request.PlannedTime : null,
					DurationMinutes = kind == JobKind.Customer ? await JobDefaults.VisitMinutesAsync(repository, companyId, cancellationToken) : JobLimits.DefaultMinutes,
					RequestId = id, CreatedByUserId = userId, CreationDate = now,
				};
				repository.Create(job);
				await repository.SaveAsync(cancellationToken);
				if (kind == JobKind.Customer) await JobChecklists.AddEveryVisitAsync(repository, companyId, job.Id, userId, now, cancellationToken);
				repository.Create(new JobEvent { JobId = job.Id, TypeId = JobEventType.Created, ToStepId = job.StepId, UserId = userId, Date = now, Note = $"From request RQ-{record.Number}" });
				record.Version++;
				Record(id, JobRequestEventType.Converted, userId, $"JOB-{job.Number}");
				await repository.SaveAsync(cancellationToken);
				return (new JobResult<CreatedJobRecordDto>(JobOutcome.Done, new CreatedJobRecordDto { Id = job.Id, Number = job.Number }), true);
			}, cancellationToken);

		public async Task<List<JobSiteDto>> SitesAsync(int companyId, int userId, int contactUserId, CancellationToken cancellationToken)
		{
			var contact = await JobContacts.FindAsync(repository, companyId, userId, contactUserId, cancellationToken);
			if (contact?.CompanyId is not int company) return [];
			return await repository.GetQueryable<CompanyLocation>(l => l.CompanyId == company).AsNoTracking().OrderBy(l => l.Name).ThenBy(l => l.Id)
				.Select(l => new JobSiteDto { Label = l.Name, Street = l.Street, City = l.City, State = l.State, Zip = l.Zip }).ToListAsync(cancellationToken);
		}
	}
}
