using db_model.BillingManagement;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>
	/// The link between a job and its invoices: the documents of type Invoice with context Job and the job as source. The job follows them:
	/// it is Invoiced while it has a live invoice (Issued or Closed; a draft and a void invoice do not count).
	/// </summary>
	public static class JobBilling
	{
		public static IQueryable<BillingDocument> Invoices(IRepository repository, int companyId) => repository.GetQueryable<BillingDocument>(
			d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Invoice && d.ContextId == BillingDocumentContext.Job);

		/// <summary>The steps in which a customer job can be invoiced.</summary>
		public static bool CanInvoice(short kind, short step) => kind == JobKind.Customer && step is JobStep.Completed or JobStep.Invoiced or JobStep.Paid;

		/// <summary>The job row locked for the rest of the transaction, and tracked. Null when the company has no such job.</summary>
		public static async Task<Job?> LockAsync(IRepository repository, int companyId, int jobId, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM job WHERE "Id" = {jobId} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await repository.GetQueryable<Job>(j => j.Id == jobId && j.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
		}

		/// <summary>
		/// Moves the job to where its invoices put it. The caller has locked the job and has a transaction, and saves. Without a note, the history
		/// names the live invoice.
		/// </summary>
		public static async Task SettleAsync(IRepository repository, Job job, int userId, DateTime now, string? note, CancellationToken cancellationToken)
		{
			var jobId = job.Id;
			var live = await Invoices(repository, job.CompanyId)
				.Where(d => d.SourceId == jobId && (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Closed))
				.OrderBy(d => d.Id).Select(d => d.Number).FirstOrDefaultAsync(cancellationToken);
			if (live != null)
			{
				if (job.StepId == JobStep.Completed && job.KindId == JobKind.Customer)
					JobMoves.Write(repository, job, JobStep.Invoiced, userId, now, null, note ?? $"Invoice {live} issued");
			}
			else if (job.StepId == JobStep.Invoiced)
				JobMoves.Write(repository, job, JobStep.Completed, userId, now, null, note);
			else if (JobSteps.IsSide(job.StepId) && job.HeldFromStepId == JobStep.Invoiced)
			{
				job.HeldFromStepId = JobStep.Completed;
				job.Version++;
			}
		}
	}
}
