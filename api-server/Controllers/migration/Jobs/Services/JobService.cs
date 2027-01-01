using System.Globalization;
using api_server.BillingManagement;
using api_server.Inventory;
using api_server.Training;
using db_model.Assets;
using db_model.Companies;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>A company task another area asks for. Texts longer than the job's columns are cut.</summary>
	public sealed record CompanyTaskDraft(string Title, string? SiteLabel, string? Scope, DateOnly? PlannedDate, TimeOnly? PlannedTime, int? AssigneeUserId, string EventNote,
		bool Unassigned = false);

	public interface IJobService
	{
		Task<JobResult<JobDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<JobResult<JobDto>> UpdateAsync(int companyId, int userId, int id, UpdateJobDto request, CancellationToken cancellationToken);
		Task<JobResult<JobDto>> MoveAsync(int companyId, int userId, int id, MoveJobDto request, CancellationToken cancellationToken);
		Task<JobResult<JobDto>> SetAssetAsync(int companyId, int userId, int id, SetJobAssetDto request, CancellationToken cancellationToken);
		/// <summary>Makes a scheduled company task with the user as its contact, inside the caller's transaction. Saves.</summary>
		Task<JobResult<CreatedJobRecordDto>> CreateTaskInTransactionAsync(int companyId, int userId, CompanyTaskDraft draft, CancellationToken cancellationToken);
	}

	public sealed class JobService(IRepository repository, TimeProvider time) : IJobService
	{
		public async Task<JobResult<JobDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var job = await repository.GetQueryable<Job>(j => j.Id == id && j.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (job == null) return JobOutcome.JobNotFound;
			var lines = await repository.GetQueryable<JobLine>(l => l.JobId == id).AsNoTracking().OrderBy(l => l.Position).ThenBy(l => l.Id).ToListAsync(cancellationToken);
			var events = await repository.GetQueryable<JobEvent>(e => e.JobId == id).AsNoTracking().OrderBy(e => e.Id).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, events.Select(e => e.UserId).Concat(job.AssigneeUserId is int a ? [a] : Array.Empty<int>()), cancellationToken);
			var (phone, email) = await JobContacts.ReachAsync(repository, companyId, userId, job.ContactUserId, cancellationToken);
			var asset = job.AssetId == null ? null
				: await repository.GetQueryable<CompanyAsset>(x => x.CompanyId == companyId && x.Id == job.AssetId).AsNoTracking().Select(x => x.AssetCode).SingleOrDefaultAsync(cancellationToken);
			// A deleted request is not linked any more.
			var requestNumber = job.RequestId == null ? null
				: await repository.GetQueryable<JobRequest>(r => r.CompanyId == companyId && r.Id == job.RequestId && !r.IsDeleted).AsNoTracking().Select(r => (int?)r.Number).SingleOrDefaultAsync(cancellationToken);
			var quotes = await JobQuoteLinks.OfJobAsync(repository, companyId, id, cancellationToken);
			var invoices = (await JobBilling.Invoices(repository, companyId).Where(d => d.SourceId == id).AsNoTracking().OrderByDescending(d => d.Id)
				.Select(d => new { d.Id, d.Number, d.StatusId, d.Total, d.PaidAmount, d.WrittenOffAmount }).ToListAsync(cancellationToken))
				.Select(d => new JobInvoiceLinkDto { Id = d.Id, Number = d.Number, StatusId = d.StatusId, Balance = DocumentRules.BalanceOf(d.StatusId, d.Total, d.PaidAmount, d.WrittenOffAmount) }).ToList();
			return new(JobOutcome.Done, new JobDto
			{
				Quotes = quotes,
				Invoices = invoices,
				CanInvoice = JobBilling.CanInvoice(job.KindId, job.StepId),
				HasWorkOrder = JobWorkOrders.Has(job),
				Id = job.Id, Number = job.Number, KindId = job.KindId, StepId = job.StepId, HeldFromStepId = job.HeldFromStepId, HoldReason = job.HoldReason, Title = job.Title,
				ContactUserId = job.ContactUserId, ContactName = job.ContactName, CompanyName = job.CompanyName, Phone = phone, Email = email,
				SiteLabel = job.SiteLabel, Street = job.Street, City = job.City, State = job.State, Zip = job.Zip, Item = job.Item,
				AssetId = job.AssetId, AssetCode = asset, Scope = job.Scope, AssigneeUserId = job.AssigneeUserId,
				AssigneeName = job.AssigneeUserId is int u ? names.GetValueOrDefault(u) : null, PlannedDate = job.PlannedDate, PlannedTime = job.PlannedTime,
				DurationMinutes = job.DurationMinutes, Total = job.Total, RequestId = requestNumber == null ? null : job.RequestId, RequestNumber = requestNumber, Version = job.Version,
				Lines = lines.Select(l => new JobLineDto { Text = l.Text, Quantity = l.Quantity, Rate = l.Rate, Amount = l.Amount }).ToList(),
				History = events.Select(e => new JobHistoryDto { TypeId = e.TypeId, FromStepId = e.FromStepId, ToStepId = e.ToStepId, Date = e.Date, By = names.GetValueOrDefault(e.UserId), Note = e.Note }).ToList(),
				AllowedSteps = JobSteps.AllowedFrom(job.KindId, job.StepId),
				CanEdit = job.StepId is not (JobStep.Closed or JobStep.Cancelled),
			});
		}

		public async Task<JobResult<CreatedJobRecordDto>> CreateTaskInTransactionAsync(int companyId, int userId, CompanyTaskDraft draft, CancellationToken cancellationToken)
		{
			if (repository.DbContext.Database.CurrentTransaction == null) throw new InvalidOperationException("CreateTaskInTransactionAsync must be called inside the caller's transaction.");
			// An unassigned task (the sample data of a demo company, which has no members yet) has a day and a time but no person.
			if (draft.Unassigned && draft.AssigneeUserId != null) throw new ArgumentException("An unassigned task has no person.", nameof(draft));
			var refused = draft.Unassigned
				? JobSchedule.RefusedWhen(draft.PlannedDate, draft.PlannedTime)
				: await JobSchedule.RefusedAsync(repository, companyId, draft.PlannedDate, draft.PlannedTime, draft.AssigneeUserId, null, cancellationToken);
			if (refused is var (field, message))
				return JobResult<CreatedJobRecordDto>.Field(field, message);
			var names = await JobContacts.NamesAsync(repository, [userId], cancellationToken);
			var company = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			var now = time.GetUtcNow().UtcDateTime;
			var job = new Job
			{
				CompanyId = companyId, Number = await JobNumbers.NextAsync(repository, companyId, JobCounterKind.Job, cancellationToken), KindId = JobKind.CompanyTask,
				StepId = JobStep.Scheduled, Title = JobText.Cut(draft.Title, JobLimits.Title)!, ContactUserId = userId,
				ContactName = JobText.Cut(names.GetValueOrDefault(userId) ?? "Unnamed", JobLimits.Name)!, ContactCompanyId = companyId, CompanyName = JobText.Cut(company, JobLimits.Name),
				SiteLabel = JobText.Cut(JobText.Clean(draft.SiteLabel), JobLimits.SiteLabel), Scope = JobText.Cut(JobText.Clean(draft.Scope), JobLimits.Scope),
				AssigneeUserId = draft.AssigneeUserId, PlannedDate = draft.PlannedDate, PlannedTime = draft.PlannedTime, DurationMinutes = JobLimits.DefaultMinutes,
				CreatedByUserId = userId, CreationDate = now,
			};
			repository.Create(job);
			await repository.SaveAsync(cancellationToken);
			repository.Create(new JobEvent { JobId = job.Id, TypeId = JobEventType.Created, ToStepId = job.StepId, UserId = userId, Date = now, Note = JobText.Cut(draft.EventNote, JobLimits.Note) });
			await repository.SaveAsync(cancellationToken);
			return new(JobOutcome.Done, new CreatedJobRecordDto { Id = job.Id, Number = job.Number });
		}

		/// <summary>Locks the job row, checks the version, runs the step and raises the version.</summary>
		private async Task<JobResult<JobDto>> ChangeAsync(int companyId, int userId, int id, int version, Func<Job, Task<JobResult<JobDto>?>> step, CancellationToken cancellationToken)
		{
			var result = await StockTransactions.RunAsync<JobResult<JobDto>>(repository, async () =>
			{
				await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM job WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var job = await repository.GetQueryable<Job>(j => j.Id == id && j.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
				if (job == null) return (JobOutcome.JobNotFound, false);
				if (job.Version != version) return (JobOutcome.JobChanged, false);
				if (await step(job) is { } refused) return (refused, false);
				// A step raises the version itself.
				if (job.Version == version) job.Version++;
				await repository.SaveAsync(cancellationToken);
				return (JobOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == JobOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		private async Task<bool> IsMemberAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			(await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).Any(m => m.UserId == userId);

		public Task<JobResult<JobDto>> UpdateAsync(int companyId, int userId, int id, UpdateJobDto d, CancellationToken cancellationToken) =>
			ChangeAsync(companyId, userId, id, d.Version, async job =>
			{
				if (job.StepId is JobStep.Closed or JobStep.Cancelled)
					return new(JobOutcome.JobStep, Message: $"This job is {JobSteps.Name(job.StepId).ToLowerInvariant()} and cannot be edited.");

				var errors = new Dictionary<string, string[]>();
				void Bad(string field, string message) => errors.TryAdd(field, [message]);
				string? Text(string field, string? value, int length)
				{
					var text = JobText.Clean(value);
					if (text?.Length > length) Bad(field, $"At most {length:N0} characters.");
					return text;
				}

				var title = Text("Title", d.Title, JobLimits.Title);
				if (title == null) Bad("Title", "Enter a title.");
				var scope = Text("Scope", d.Scope, JobLimits.Scope);
				var item = Text("Item", d.Item, JobLimits.Item);
				var label = Text("Site", d.Site?.Label, JobLimits.SiteLabel);
				var street = Text("Site", d.Site?.Street, JobLimits.Street);
				var city = Text("Site", d.Site?.City, JobLimits.City);
				var state = Text("Site", d.Site?.State, JobLimits.State);
				var zip = Text("Site", d.Site?.Zip, JobLimits.Zip);

				JobContact? contact = null;
				if (d.ContactUserId != job.ContactUserId)
				{
					contact = await JobContacts.FindAsync(repository, companyId, userId, d.ContactUserId, cancellationToken);
					if (contact == null) Bad("ContactUserId", "Choose a person from your contacts or your company.");
					else if ((contact.CompanyId == companyId ? JobKind.CompanyTask : JobKind.Customer) != job.KindId)
						Bad("ContactUserId", job.KindId == JobKind.CompanyTask ? "This is work for your company: choose one of your own people." : "This is a customer job: choose a customer contact.");
				}
				if (d.AssetId is int asset && asset != job.AssetId
					&& !await repository.GetQueryable<CompanyAsset>(x => x.CompanyId == companyId && x.Id == asset).AnyAsync(cancellationToken))
					Bad("AssetId", "Choose an asset of your company.");
				if (d.AssigneeUserId is int person && person != job.AssigneeUserId && !await IsMemberAsync(companyId, person, cancellationToken))
					Bad("AssigneeUserId", "Choose an active member of your company.");
				if (JobSteps.NeedsSchedule(job.StepId))
				{
					var step = JobSteps.Name(job.StepId).ToLowerInvariant();
					if (d.PlannedDate == null) Bad("PlannedDate", $"A job that is {step} keeps a day.");
					if (d.PlannedTime == null) Bad("PlannedTime", $"A job that is {step} keeps a time.");
					if (d.AssigneeUserId == null) Bad("AssigneeUserId", $"A job that is {step} keeps a person.");
				}
				if (d.DurationMinutes is < 1 or > JobLimits.MaxMinutes) Bad("DurationMinutes", $"From 1 to {JobLimits.MaxMinutes:N0} minutes.");

				var asked = d.Lines ?? [];
				var lines = new List<JobLine>();
				if (asked.Count > JobLimits.Lines) Bad("Lines", $"A job has at most {JobLimits.Lines} lines.");
				else
				{
					foreach (var (line, position) in asked.Select((l, i) => (l, i)))
					{
						var text = JobText.Clean(line.Text);
						if (text == null || text.Length > JobLimits.LineText) Bad("Lines", $"Every line has a text of 1 to {JobLimits.LineText} characters.");
						else if (line.Quantity <= 0 || line.Quantity > JobLimits.Quantity || line.Quantity != Math.Round(line.Quantity, 2)) Bad("Lines", "Every quantity is above 0, with at most 2 decimals.");
						else if (line.Rate < 0 || line.Rate > JobLimits.Money || line.Rate != Math.Round(line.Rate, 2)) Bad("Lines", "Every rate is 0 or more, with at most 2 decimals.");
						else lines.Add(new JobLine { JobId = id, Position = position, Text = text, Quantity = line.Quantity, Rate = line.Rate, Amount = DocumentRules.LineAmount(line.Quantity, line.Rate) });
					}
				}
				var total = lines.Sum(l => l.Amount);
				if (total > JobLimits.Total) Bad("Lines", "The total is too large.");
				if (errors.Count > 0) return new(JobOutcome.Invalid, Errors: errors);

				job.Title = title!;
				job.Scope = scope;
				job.Item = item;
				job.SiteLabel = label;
				job.Street = street;
				job.City = city;
				job.State = state;
				job.Zip = zip;
				if (contact != null)
				{
					job.ContactUserId = contact.UserId;
					job.ContactName = JobText.Cut(contact.Name, JobLimits.Name)!;
					job.ContactCompanyId = contact.CompanyId;
					job.CompanyName = JobText.Cut(contact.CompanyName, JobLimits.Name);
				}
				job.AssetId = d.AssetId;
				job.AssigneeUserId = d.AssigneeUserId;
				job.PlannedDate = d.PlannedDate;
				job.PlannedTime = d.PlannedTime;
				job.DurationMinutes = d.DurationMinutes;
				job.Total = total;
				await repository.DbContext.Set<JobLine>().Where(l => l.JobId == id).ExecuteDeleteAsync(cancellationToken);
				foreach (var line in lines) repository.Create(line);
				repository.Create(new JobEvent { JobId = id, TypeId = JobEventType.Edited, UserId = userId, Date = time.GetUtcNow().UtcDateTime });
				return null;
			}, cancellationToken);

		public Task<JobResult<JobDto>> SetAssetAsync(int companyId, int userId, int id, SetJobAssetDto d, CancellationToken cancellationToken) =>
			ChangeAsync(companyId, userId, id, d.Version, async job =>
			{
				if (job.StepId is JobStep.Closed or JobStep.Cancelled)
					return new(JobOutcome.JobStep, Message: $"This job is {JobSteps.Name(job.StepId).ToLowerInvariant()} and cannot be edited.");
				JobResult<JobDto> Bad(string message) => new(JobOutcome.Invalid, Errors: new Dictionary<string, string[]> { ["AssetId"] = [message] });
				var status = await repository.GetQueryable<CompanyAsset>(x => x.CompanyId == companyId && x.Id == d.AssetId).AsNoTracking().Select(x => (short?)x.StatusId).SingleOrDefaultAsync(cancellationToken);
				if (status == null) return Bad("Choose an asset of your company.");
				if (status is AssetStatus.Sold or AssetStatus.InShop or AssetStatus.OutOfService) return Bad("A sold asset, or one in the shop or out of service, cannot be assigned.");
				job.AssetId = d.AssetId;
				repository.Create(new JobEvent { JobId = id, TypeId = JobEventType.Edited, UserId = userId, Date = time.GetUtcNow().UtcDateTime });
				return null;
			}, cancellationToken);

		public Task<JobResult<JobDto>> MoveAsync(int companyId, int userId, int id, MoveJobDto d, CancellationToken cancellationToken) =>
			ChangeAsync(companyId, userId, id, d.Version, async job =>
			{
				var from = job.StepId;
				var to = d.StepId;
				if (to < JobStep.Request || to > JobStep.Cancelled || !JobSteps.Allowed(job.KindId, from, to))
					return new(JobOutcome.JobStep, Message: $"This job is at \"{JobSteps.Name(from)}\" and cannot be moved there.");
				var note = JobText.Clean(d.Note);
				if (note?.Length > JobLimits.Note) return JobResult<JobDto>.Field("Note", $"At most {JobLimits.Note} characters.");
				if (to == JobStep.OnHold && note == null) return JobResult<JobDto>.Field("Note", "Say why it is on hold.");

				string? schedule = null;
				// Several steps may be taken at once, so every step that needs a plan asks for it, not Scheduled alone.
				if (JobSteps.NeedsSchedule(to))
				{
					var date = d.PlannedDate ?? job.PlannedDate;
					var at = d.PlannedTime ?? job.PlannedTime;
					var who = d.AssigneeUserId ?? job.AssigneeUserId;
					if (date == null) return JobResult<JobDto>.Field("PlannedDate", "Choose the day.");
					if (at == null) return JobResult<JobDto>.Field("PlannedTime", "Choose the time.");
					if (who == null) return JobResult<JobDto>.Field("AssigneeUserId", "Choose who does it.");
					if (who != job.AssigneeUserId && !await IsMemberAsync(companyId, who.Value, cancellationToken))
						return JobResult<JobDto>.Field("AssigneeUserId", "Choose an active member of your company.");
					job.PlannedDate = date;
					job.PlannedTime = at;
					job.AssigneeUserId = who;
					if (d.PlannedDate != null || d.PlannedTime != null || d.AssigneeUserId != null)
						schedule = string.Create(CultureInfo.InvariantCulture, $"{date:yyyy-MM-dd} {at:HH:mm}");
				}
				var now = time.GetUtcNow().UtcDateTime;
				JobMoves.Write(repository, job, to, userId, now, note, note ?? schedule);
				// A job that comes back from a hold or a return visit with an issued invoice goes on to Invoiced.
				if (to == JobStep.Completed) await JobBilling.SettleAsync(repository, job, userId, now, null, cancellationToken);
				return null;
			}, cancellationToken);
	}
}
