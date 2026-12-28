using api_server.BillingManagement;
using db_model.BillingManagement;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>An open job and the groups of Home's Jobs section it is in; it can be in several.</summary>
	public sealed class JobAttentionRow
	{
		public Job Job { get; set; } = default!;
		public bool Late { get; set; }
		public bool RequiresInvoicing { get; set; }
		public bool Unscheduled { get; set; }
		public bool ActionRequired { get; set; }
	}

	/// <summary>
	/// The one place of the four groups of jobs that need attention (<c>JL_ATTENTION</c> of the design): Home's counts and rows, its next steps and the
	/// job list they open use it.
	/// </summary>
	public static class JobAttention
	{
		public const string Late = "late", Invoice = "invoice", Unscheduled = "unscheduled", Action = "action";

		/// <summary>The jobs not closed and not cancelled.</summary>
		public static IQueryable<JobAttentionRow> Rows(IRepository repository, int companyId, DateOnly today)
		{
			// A draft counts as an invoice.
			var invoices = JobBilling.Invoices(repository, companyId).Where(d => d.StatusId != BillingDocumentStatus.Void);
			return repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.StepId != JobStep.Closed && j.StepId != JobStep.Cancelled).AsNoTracking()
				.Select(j => new JobAttentionRow
				{
					Job = j,
					Late = j.PlannedDate < today && (j.StepId == JobStep.Scheduled || j.StepId == JobStep.Dispatched || j.StepId == JobStep.EnRoute || j.StepId == JobStep.OnSite),
					RequiresInvoicing = j.KindId == JobKind.Customer && j.StepId == JobStep.Completed && !invoices.Any(d => d.SourceId == j.Id),
					Unscheduled = j.StepId == JobStep.Request || j.StepId == JobStep.Approved,
					ActionRequired = j.StepId == JobStep.OnHold || j.StepId == JobStep.ReturnVisit,
				});
		}

		public static IQueryable<JobAttentionRow> Any(IQueryable<JobAttentionRow> rows) =>
			rows.Where(r => r.Late || r.RequiresInvoicing || r.Unscheduled || r.ActionRequired);

		/// <summary>The rows of one group; all of them for any other value.</summary>
		public static IQueryable<JobAttentionRow> Of(IQueryable<JobAttentionRow> rows, string group) => group switch
		{
			Late => rows.Where(r => r.Late),
			Invoice => rows.Where(r => r.RequiresInvoicing),
			Unscheduled => rows.Where(r => r.Unscheduled),
			Action => rows.Where(r => r.ActionRequired),
			_ => rows,
		};

		/// <summary>The groups first, then active work, then completed or later; by planned day, without a day last.</summary>
		public static IQueryable<JobAttentionRow> Ordered(IQueryable<JobAttentionRow> rows) =>
			rows.OrderBy(r => r.Late || r.RequiresInvoicing || r.Unscheduled || r.ActionRequired ? 0
					: r.Job.StepId == JobStep.Completed || r.Job.StepId == JobStep.Invoiced || r.Job.StepId == JobStep.Paid ? 2 : 1)
				.ThenBy(r => r.Job.PlannedDate == null).ThenBy(r => r.Job.PlannedDate).ThenBy(r => r.Job.Number).ThenBy(r => r.Job.Id);
	}
}
