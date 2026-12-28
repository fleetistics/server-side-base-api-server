using api_server.Training;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	public enum JobOutcome
	{
		Done,
		Invalid,
		RequestNotFound,
		/// <summary>The request became a job and cannot be changed.</summary>
		RequestConverted,
		RequestArchived,
		/// <summary>The step does not fit where the request is.</summary>
		RequestStatus,
		RequestChanged,
		JobNotFound,
		JobStep,
		JobChanged,
		QuoteNotFound,
		/// <summary>The step does not fit the quote's status.</summary>
		QuoteStatus,
		QuoteChanged,
		/// <summary>A new expiry date is needed first.</summary>
		QuoteExpired,
		TaskNotFound,
		TaskChanged,
	}

	public sealed record JobResult<T>(JobOutcome Outcome, T? Value = default, IDictionary<string, string[]>? Errors = null, string? Message = null)
	{
		public static implicit operator JobResult<T>(JobOutcome outcome) => new(outcome);
		public static JobResult<T> Field(string field, string message) => new(JobOutcome.Invalid, Errors: new Dictionary<string, string[]> { [field] = [message] });
	}

	/// <summary>Which step a job may move to: <c>jlCanMove</c> of the design.</summary>
	public static class JobSteps
	{
		private static readonly short[] Customer = [JobStep.Request, JobStep.Quoted, JobStep.Approved, JobStep.Scheduled, JobStep.Dispatched, JobStep.EnRoute, JobStep.OnSite,
			JobStep.Completed, JobStep.Invoiced, JobStep.Paid, JobStep.Closed];
		/// <summary>A company task is never quoted or billed.</summary>
		private static readonly short[] CompanyTask = [JobStep.Request, JobStep.Scheduled, JobStep.Dispatched, JobStep.EnRoute, JobStep.OnSite, JobStep.Completed, JobStep.Closed];

		private static readonly string[] Names = ["Request", "Quote", "Approved", "Scheduled", "Dispatched", "En route", "On site", "Completed", "Invoiced", "Paid", "Closed",
			"On hold", "Return visit needed", "Cancelled"];

		public static string Name(short step) => Names[step - 1];

		public static bool IsSide(short step) => step is JobStep.OnHold or JobStep.ReturnVisit or JobStep.Cancelled;

		public static bool CanMove(short kind, short from, short to)
		{
			var list = kind == JobKind.CompanyTask ? CompanyTask : Customer;
			if (to == from) return false;
			if (from is JobStep.Cancelled or JobStep.Closed) return to == JobStep.Scheduled && from == JobStep.Cancelled;
			if (IsSide(to)) return true;
			var b = Array.IndexOf(list, to);
			if (b < 0) return false;
			var done = Array.IndexOf(list, JobStep.Completed);
			if (IsSide(from)) return b <= done && b >= Array.IndexOf(list, JobStep.Scheduled);
			var a = Array.IndexOf(list, from);
			if (b == a - 1) return true;
			if (b < a) return false;
			return b <= done || b == a + 1;
		}

		/// <summary>Quote, Invoiced and Paid are set by the records that make them, never by hand. An invoiced job goes back to Completed only when its invoice is voided.</summary>
		public static bool ByHand(short to) => to is not (JobStep.Quoted or JobStep.Invoiced or JobStep.Paid);

		public static bool Allowed(short kind, short from, short to) =>
			ByHand(to) && !(from == JobStep.Invoiced && to == JobStep.Completed) && CanMove(kind, from, to);

		public static List<short> AllowedFrom(short kind, short from) =>
			Enumerable.Range(1, Names.Length).Select(i => (short)i).Where(to => Allowed(kind, from, to)).ToList();

		/// <summary>The steps in which the planned day, time and person cannot be emptied.</summary>
		public static bool NeedsSchedule(short step) => step is JobStep.Scheduled or JobStep.Dispatched or JobStep.EnRoute or JobStep.OnSite;
	}

	public static class JobMoves
	{
		/// <summary>
		/// Writes a step on a tracked job: the step, what it was held from, the version and the history. The caller locks the job, checks that the move
		/// is allowed and saves.
		/// </summary>
		public static void Write(IRepository repository, Job job, short to, int userId, DateTime now, string? reason, string? eventNote)
		{
			var from = job.StepId;
			if (JobSteps.IsSide(to))
			{
				if (!JobSteps.IsSide(from)) job.HeldFromStepId = from;
				job.HoldReason = reason;
			}
			else
			{
				job.HeldFromStepId = null;
				job.HoldReason = null;
			}
			job.StepId = to;
			job.Version++;
			repository.Create(new JobEvent { JobId = job.Id, TypeId = JobEventType.Step, FromStepId = from, ToStepId = to, UserId = userId, Date = now, Note = JobText.Cut(eventNote, JobLimits.Note) });
		}
	}

	public static class JobNumbers
	{
		/// <summary>The next number of the company, from 1001. Call inside the transaction that creates the record.</summary>
		public static async Task<int> NextAsync(IRepository repository, int companyId, short kind, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("A number needs a transaction.");
			// ToListAsync, not Single: that would wrap the statement in a subquery, which INSERT ... RETURNING cannot be.
			var numbers = await db.Database.SqlQuery<int>($"""
				INSERT INTO job_counter ("CompanyId", "Kind", "LastNumber")
				VALUES ({companyId}, {kind}, {JobLimits.FirstNumber})
				ON CONFLICT ("CompanyId", "Kind") DO UPDATE SET "LastNumber" = job_counter."LastNumber" + 1
				RETURNING "LastNumber" AS "Value"
				""").ToListAsync(cancellationToken);
			return numbers.Single();
		}
	}

	/// <summary>The day, time and person of a company task: the same checks wherever one is made.</summary>
	public static class JobSchedule
	{
		/// <summary>The same for the day and the time alone.</summary>
		public static (string Field, string Message)? RefusedWhen(DateOnly? day, TimeOnly? time) =>
			day == null ? ("PlannedDate", "Choose the day.") : time == null ? ("PlannedTime", "Choose the time.") : null;

		/// <summary>The field and why it is refused, or null. <paramref name="knownUserId"/> is a person already chosen for the work, who needs no new check.</summary>
		public static async Task<(string Field, string Message)?> RefusedAsync(IRepository repository, int companyId, DateOnly? day, TimeOnly? time, int? assigneeUserId,
			int? knownUserId, CancellationToken cancellationToken)
		{
			if (RefusedWhen(day, time) is { } when) return when;
			if (assigneeUserId == null) return ("AssigneeUserId", "Choose who does it.");
			if (assigneeUserId != knownUserId && (await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).All(m => m.UserId != assigneeUserId))
				return ("AssigneeUserId", "Choose an active member of your company.");
			return null;
		}
	}

	public static class JobText
	{
		public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		public static string? Cut(string? value, int length) => value?.Length > length ? value[..length] : value;
	}
}
