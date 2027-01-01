using System.Globalization;
using System.Linq.Expressions;
using api_server.BillingManagement;
using api_server.CompanySettings;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.Jobs;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>
	/// The one place that says which jobs have a work order: from Approved on. A job on hold, waiting for a return visit or cancelled has one when the
	/// step it was held from had one.
	/// </summary>
	public static class JobWorkOrders
	{
		public static readonly Expression<Func<Job, bool>> Exists = j =>
			(j.StepId >= JobStep.Approved && j.StepId <= JobStep.Closed)
			|| (j.StepId >= JobStep.OnHold && (j.HeldFromStepId ?? JobStep.Scheduled) >= JobStep.Approved);

		private static readonly Func<Job, bool> Compiled = Exists.Compile();

		public static bool Has(Job job) => Compiled(job);
	}

	public interface IJobDocumentService
	{
		Task<JobDocumentPageDto> ListAsync(int companyId, string? stage, string? search, int page, CancellationToken cancellationToken);
		Task<JobDocumentSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken);
		Task<JobDocumentSellerDto> SellerAsync(int companyId, CancellationToken cancellationToken);
	}

	public sealed class JobDocumentService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : IJobDocumentService
	{
		private const int PageSize = 50;
		// The order of documents changed at the same moment.
		private const int QuoteKey = 1, WorkOrderKey = 2, InvoiceKey = 3;

		/// <summary>What the three sources are united on; the rest of a row is read for the page only.</summary>
		private sealed class Key
		{
			public int Stage { get; set; }
			public int Id { get; set; }
			public DateTime Updated { get; set; }
		}

		private sealed class Linked
		{
			public BillingDocument Document { get; set; } = default!;
			public Job Job { get; set; } = default!;
			public string CompanyName { get; set; } = default!;
		}

		private IQueryable<Job> Jobs(int companyId) => repository.GetQueryable<Job>(j => j.CompanyId == companyId).AsNoTracking();

		/// <summary>The documents that belong to a job of the company, each with the job and the buyer company's name.</summary>
		private IQueryable<Linked> WithJob(IQueryable<BillingDocument> documents, int companyId) =>
			from d in documents.AsNoTracking()
			join j in Jobs(companyId) on d.SourceId equals (int?)j.Id
			join c in repository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
			select new Linked { Document = d, Job = j, CompanyName = c.Name };

		private IQueryable<Linked> Quotes(int companyId) => WithJob(JobQuoteLinks.Quotes(repository, companyId), companyId);

		private IQueryable<Linked> Invoices(int companyId) => WithJob(JobBilling.Invoices(repository, companyId), companyId);

		private IQueryable<Job> WorkOrders(int companyId) => Jobs(companyId).Where(JobWorkOrders.Exists);

		// The sets of the summary's figures; the list's stage filters show the same ones.
		private static IQueryable<Linked> OpenQuotes(IQueryable<Linked> rows) =>
			rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Draft || r.Document.StatusId == BillingDocumentStatus.Sent);

		private static IQueryable<Job> InProgress(IQueryable<Job> jobs) =>
			jobs.Where(j => (j.StepId >= JobStep.Approved && j.StepId <= JobStep.OnSite) || j.StepId == JobStep.OnHold || j.StepId == JobStep.ReturnVisit);

		private static IQueryable<Linked> Billed(IQueryable<Linked> rows) =>
			rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Issued || r.Document.StatusId == BillingDocumentStatus.Closed);

		private IQueryable<Linked> Outstanding(int companyId) =>
			WithJob(BillingBalanceReader.Open(repository.GetQueryable<BillingDocument>(), companyId).Where(d => d.ContextId == BillingDocumentContext.Job), companyId);

		private IQueryable<int?> People(string like) => repository.GetQueryable<User>(u => EF.Functions.ILike(EF.Functions.Collate(u.DisplayName!, "default"), like, "\\")
			|| EF.Functions.ILike(EF.Functions.Collate(u.FirstName + " " + u.LastName, "default"), like, "\\")).Select(u => (int?)u.Id);

		private static (string Like, int JobNumber) Terms(string text)
		{
			var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
			// "JOB-1001" or "1001" also finds the job's number.
			var digits = text.StartsWith("JOB-", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
			return (like, int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0);
		}

		private IQueryable<Linked> MatchingQuotes(IQueryable<Linked> rows, string? search)
		{
			if (JobText.Clean(search) is not { } text) return rows;
			var (like, number) = Terms(text);
			var people = People(like);
			return rows.Where(r => r.Job.Number == number
				|| EF.Functions.ILike(EF.Functions.Collate(r.Document.Number, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.CompanyName, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.Job.Title, "default"), like, "\\")
				|| people.Contains(r.Document.BuyerContactUserId));
		}

		private IQueryable<Linked> MatchingInvoices(IQueryable<Linked> rows, string? search)
		{
			if (JobText.Clean(search) is not { } text) return rows;
			var (like, number) = Terms(text);
			var people = People(like);
			// An issued invoice keeps the buyer's names as they were; a draft has none yet.
			return rows.Where(r => r.Job.Number == number
				|| EF.Functions.ILike(EF.Functions.Collate(r.Document.Number, "default"), like, "\\")
				|| (r.Document.BuyerName != null && EF.Functions.ILike(EF.Functions.Collate(r.Document.BuyerName, "default"), like, "\\"))
				|| (r.Document.BuyerName == null && EF.Functions.ILike(EF.Functions.Collate(r.CompanyName, "default"), like, "\\"))
				|| (r.Document.BuyerContactName != null && EF.Functions.ILike(EF.Functions.Collate(r.Document.BuyerContactName, "default"), like, "\\"))
				|| (r.Document.BuyerContactName == null && people.Contains(r.Document.BuyerContactUserId))
				|| EF.Functions.ILike(EF.Functions.Collate(r.Job.Title, "default"), like, "\\"));
		}

		private static IQueryable<Job> MatchingWorkOrders(IQueryable<Job> jobs, string? search)
		{
			if (JobText.Clean(search) is not { } text) return jobs;
			var (like, number) = Terms(text);
			return jobs.Where(j => j.Number == number
				|| EF.Functions.ILike(EF.Functions.Collate(j.CompanyName!, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(j.ContactName, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(j.Title, "default"), like, "\\"));
		}

		/// <summary>The documents of one stage, or of all, as one query. Each source is filtered before the union: their text columns differ in collation.</summary>
		private IQueryable<Key> Keys(int companyId, string? stage, string? search)
		{
			var sources = new List<IQueryable<Key>>();
			var quotesOnly = stage is JobDocumentStage.Quote or JobDocumentStage.OpenQuotes;
			var workOrdersOnly = stage is JobDocumentStage.WorkOrder or JobDocumentStage.ActiveWorkOrders;
			var invoicesOnly = stage is JobDocumentStage.Invoice or JobDocumentStage.BilledInvoices or JobDocumentStage.OutstandingInvoices;
			if (!workOrdersOnly && !invoicesOnly)
				sources.Add(MatchingQuotes(stage == JobDocumentStage.OpenQuotes ? OpenQuotes(Quotes(companyId)) : Quotes(companyId), search).Select(r => new Key { Stage = QuoteKey, Id = r.Document.Id, Updated = r.Document.LatestUpdate }));
			if (!quotesOnly && !invoicesOnly)
			{
				var events = repository.GetQueryable<JobEvent>().AsNoTracking();
				sources.Add(MatchingWorkOrders(stage == JobDocumentStage.ActiveWorkOrders ? InProgress(WorkOrders(companyId)) : WorkOrders(companyId), search)
					.Select(j => new Key { Stage = WorkOrderKey, Id = j.Id, Updated = events.Where(e => e.JobId == j.Id).Max(e => (DateTime?)e.Date) ?? j.CreationDate }));
			}
			if (!quotesOnly && !workOrdersOnly)
				sources.Add(MatchingInvoices(stage switch
				{
					JobDocumentStage.BilledInvoices => Billed(Invoices(companyId)),
					JobDocumentStage.OutstandingInvoices => Outstanding(companyId),
					_ => Invoices(companyId),
				}, search).Select(r => new Key { Stage = InvoiceKey, Id = r.Document.Id, Updated = r.Document.LatestUpdate }));
			return sources.Aggregate((all, next) => all.Concat(next));
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		public async Task<JobDocumentPageDto> ListAsync(int companyId, string? stage, string? search, int page, CancellationToken cancellationToken)
		{
			var keys = Keys(companyId, stage, search);
			var found = await keys.OrderByDescending(k => k.Updated).ThenBy(k => k.Stage).ThenBy(k => k.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			return new JobDocumentPageDto
			{
				Items = await RowsAsync(companyId, found, cancellationToken), TotalMatching = await keys.CountAsync(cancellationToken),
				All = await Keys(companyId, null, null).CountAsync(cancellationToken), Page = page, PageSize = PageSize,
			};
		}

		/// <summary>The details of one page, one query per stage, in the order of the keys.</summary>
		private async Task<List<JobDocumentRowDto>> RowsAsync(int companyId, List<Key> keys, CancellationToken cancellationToken)
		{
			List<int> Ids(int stage) => keys.Where(k => k.Stage == stage).Select(k => k.Id).ToList();
			var quoteIds = Ids(QuoteKey);
			var jobIds = Ids(WorkOrderKey);
			var invoiceIds = Ids(InvoiceKey);
			var quotes = quoteIds.Count == 0 ? [] : await Quotes(companyId).Where(r => quoteIds.Contains(r.Document.Id)).ToListAsync(cancellationToken);
			var jobs = jobIds.Count == 0 ? [] : await Jobs(companyId).Where(j => jobIds.Contains(j.Id)).ToListAsync(cancellationToken);
			var invoices = invoiceIds.Count == 0 ? [] : await Invoices(companyId).Where(r => invoiceIds.Contains(r.Document.Id)).ToListAsync(cancellationToken);
			var people = quotes.Concat(invoices).Select(r => r.Document.BuyerContactUserId).OfType<int>().Distinct().ToList();
			var names = people.Count == 0 ? [] : await JobContacts.NamesAsync(repository, people, cancellationToken);
			var today = keys.Count == 0 ? default : await TodayAsync(companyId, cancellationToken);

			string Name(int? userId) => userId is int id ? names.GetValueOrDefault(id) ?? "" : "";
			var rows = new Dictionary<(int, int), JobDocumentRowDto>();
			foreach (var r in quotes)
			{
				rows[(QuoteKey, r.Document.Id)] = new JobDocumentRowDto
				{
					Stage = JobDocumentStage.Quote, Id = r.Document.Id, Number = r.Document.Number, JobId = r.Job.Id, JobNumber = r.Job.Number, JobTitle = r.Job.Title,
					CustomerName = r.CompanyName, ContactName = Name(r.Document.BuyerContactUserId), Total = r.Document.Total, StatusId = r.Document.StatusId,
					IsExpired = DocumentRules.IsExpired(r.Document.StatusId, r.Document.ExpiryDate, today), Updated = r.Document.LatestUpdate,
				};
			}
			foreach (var r in invoices)
			{
				var d = r.Document;
				rows[(InvoiceKey, d.Id)] = new JobDocumentRowDto
				{
					Stage = JobDocumentStage.Invoice, Id = d.Id, Number = d.Number, JobId = r.Job.Id, JobNumber = r.Job.Number, JobTitle = r.Job.Title,
					CustomerName = d.BuyerName ?? r.CompanyName, ContactName = d.BuyerContactName ?? Name(d.BuyerContactUserId), Total = d.Total, StatusId = d.StatusId,
					ShownStatus = DocumentRules.ShownStatus(d.StatusId, d.Total, d.PaidAmount, d.WrittenOffAmount, d.DueDate, today), Updated = d.LatestUpdate,
				};
			}
			var updated = keys.Where(k => k.Stage == WorkOrderKey).ToDictionary(k => k.Id, k => k.Updated);
			foreach (var j in jobs)
			{
				rows[(WorkOrderKey, j.Id)] = new JobDocumentRowDto
				{
					Stage = JobDocumentStage.WorkOrder, Id = j.Id, Number = $"JOB-{j.Number}", JobId = j.Id, JobNumber = j.Number, JobTitle = j.Title,
					CustomerName = string.IsNullOrEmpty(j.CompanyName) ? j.ContactName : j.CompanyName, ContactName = j.ContactName, Total = j.Total, StepId = j.StepId,
					Updated = updated[j.Id],
				};
			}
			return keys.Select(k => rows.GetValueOrDefault((k.Stage, k.Id))).OfType<JobDocumentRowDto>().ToList();
		}

		public async Task<JobDocumentSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken)
		{
			var quotes = await OpenQuotes(Quotes(companyId)).CountAsync(cancellationToken);
			var workOrders = await InProgress(WorkOrders(companyId)).CountAsync(cancellationToken);
			var invoices = await Billed(Invoices(companyId)).CountAsync(cancellationToken);
			var outstanding = await Outstanding(companyId).SumAsync(r => r.Document.Total - r.Document.PaidAmount - r.Document.WrittenOffAmount, cancellationToken);
			return new JobDocumentSummaryDto { Quotes = quotes, WorkOrders = workOrders, Invoices = invoices, Outstanding = outstanding };
		}

		public async Task<JobDocumentSellerDto> SellerAsync(int companyId, CancellationToken cancellationToken)
		{
			var name = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleOrDefaultAsync(cancellationToken);
			var location = await repository.GetQueryable<CompanyLocation>(l => l.CompanyId == companyId).AsNoTracking().OrderByDescending(l => l.IsBilling).ThenBy(l => l.Id)
				.Select(l => new { l.Street, l.City, l.State, l.Zip }).FirstOrDefaultAsync(cancellationToken);
			var phone = await repository.GetQueryable<CompanyInfo>(i => i.CompanyId == companyId).AsNoTracking().Select(i => i.MainPhone).FirstOrDefaultAsync(cancellationToken);
			return new JobDocumentSellerDto
			{
				Name = name ?? "",
				Address = location == null ? null : InvoiceRules.Address(location.Street, location.City, location.State, location.Zip),
				Phone = JobText.Clean(phone),
			};
		}
	}
}
