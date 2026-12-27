using db_model.BillingManagement;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>
	/// The link between a job and its invoices: the documents of type Invoice with context Job and the job as source. The job follows them:
	/// it is Invoiced or Paid by its live invoices (Issued or Closed; a draft and a void invoice do not count).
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

		private static bool Follows(short step) => step is JobStep.Completed or JobStep.Invoiced or JobStep.Paid;

		/// <summary>
		/// The one place that moves a job because of an invoice or a payment. No live invoice: Completed. One with a balance: Invoiced. None with a
		/// balance and something paid: Paid; all written off: Invoiced. A job held from one of these steps gets it as its step to return to. The caller
		/// has locked the job and has a transaction, and saves. Without a note, the history text fits the step.
		/// </summary>
		public static async Task SettleAsync(IRepository repository, Job job, int userId, DateTime now, string? note, CancellationToken cancellationToken)
		{
			var jobId = job.Id;
			var live = await Invoices(repository, job.CompanyId)
				.Where(d => d.SourceId == jobId && (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Closed))
				.OrderBy(d => d.Id).Select(d => new { d.Number, d.Total, d.PaidAmount, d.WrittenOffAmount }).ToListAsync(cancellationToken);
			var target = live.Count == 0 ? JobStep.Completed
				: live.Any(d => d.Total - d.PaidAmount - d.WrittenOffAmount > 0) ? JobStep.Invoiced
				: live.Any(d => d.PaidAmount > 0) ? JobStep.Paid
				: JobStep.Invoiced;
			if (job.KindId == JobKind.Customer && Follows(job.StepId) && job.StepId != target)
				JobMoves.Write(repository, job, target, userId, now, null, note ?? (target == JobStep.Paid ? "Invoices paid" : target == JobStep.Invoiced ? $"Invoice {live[0].Number} issued" : null));
			else if (JobSteps.IsSide(job.StepId) && job.HeldFromStepId is short held && Follows(held) && held != target)
			{
				job.HeldFromStepId = target;
				job.Version++;
			}
		}
	}
}
