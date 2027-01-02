using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Jobs;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.SalesManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SalesManagement
{
	public interface ISalesOverviewService
	{
		Task<SalesDashboardDto> DashboardAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<SalesActivityPageDto> ActivitiesAsync(int companyId, int userId, SalesActivityListQuery query, CancellationToken cancellationToken);
		Task<SalesInvoicePageDto> InvoicesAsync(int companyId, int userId, SalesInvoiceListQuery query, CancellationToken cancellationToken);
		Task<SalesInvoiceSummaryDto> InvoiceSummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	/// <summary>The dashboard, the open sales activities and the Sales invoices. Reads only.</summary>
	public sealed class SalesOverviewService(IRepository repository, ICompanySettingsService settings, IPipelineService pipeline, IOpportunitiesService opportunities,
		ISalesQuoteService quotes, TimeProvider time) : ISalesOverviewService
	{
		public const int PageSize = 25;

		public async Task<SalesDashboardDto> DashboardAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			// Each figure is the one of the tab it opens.
			var entries = await pipeline.SummaryAsync(companyId, userId, new PipelineSummaryQuery(), cancellationToken);
			var deals = await opportunities.SummaryAsync(companyId, userId, cancellationToken);
			var quoteFigures = await quotes.SummaryAsync(companyId, userId, cancellationToken);
			var invoiceFigures = await InvoiceSummaryAsync(companyId, userId, cancellationToken);
			return new SalesDashboardDto
			{
				PipelineOpenValue = entries.OpenValue, OpportunityOpenValue = deals.OpenValue,
				QuotesAwaiting = quoteFigures.Awaiting, QuotesAwaitingValue = quoteFigures.AwaitingValue,
				InvoicesOutstandingCount = invoiceFigures.OutstandingCount, InvoicesOutstanding = invoiceFigures.Outstanding,
			};
		}

		// ---------------------------------------------------------------- open activities

		public async Task<SalesActivityPageDto> ActivitiesAsync(int companyId, int userId, SalesActivityListQuery query, CancellationToken cancellationToken)
		{
			var zone = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zone, time.GetUtcNow(), out _);
			var start = SalesQueries.StartOfDay(zone, today);
			var end = SalesQueries.StartOfDay(zone, today.AddDays(1));

			var open = SalesQueries.Activities(repository, companyId, userId).Where(a => a.StatusId == ActivityStatus.Scheduled);
			var rows = query.UserId is int person ? open.Where(a => (a.AssignedToUserId ?? a.CreatedByUserId) == person) : open;
			var figures = await rows.GroupBy(a => a.StartAt < start ? 0 : a.StartAt < end ? 1 : 2).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			int Of(int bucket) => figures.FirstOrDefault(f => f.Key == bucket)?.Count ?? 0;

			rows = query.Status switch
			{
				"overdue" => rows.Where(a => a.StartAt < start),
				"today" => rows.Where(a => a.StartAt >= start && a.StartAt < end),
				"upcoming" => rows.Where(a => a.StartAt >= end),
				_ => rows,
			};
			var total = await rows.CountAsync(cancellationToken);
			var page = Math.Clamp(query.Page, 1, 1_000_000);
			var found = await rows.OrderBy(a => a.StartAt).ThenBy(a => a.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);

			var users = await open.Select(a => a.AssignedToUserId ?? a.CreatedByUserId).Where(id => id != null).Distinct().ToListAsync(cancellationToken);
			var userIds = users.Select(id => id!.Value).ToList();
			var names = await JobContacts.NamesAsync(repository,
				userIds.Concat(found.Where(a => a.ContactUserId != null).Select(a => a.ContactUserId!.Value)), cancellationToken);
			var companyIds = found.Select(a => a.CompanyId!.Value).Distinct().ToList();
			var companies = await repository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Name }).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			string? Name(int? id) => id is int value ? names.GetValueOrDefault(value) : null;

			return new SalesActivityPageDto
			{
				Items = found.Select(a => new SalesActivityRowDto
				{
					Id = a.Id, Subject = a.Subject, TypeId = a.TypeId, PriorityId = a.PriorityId, StartAt = a.StartAt, CompanyId = a.CompanyId!.Value,
					CompanyName = companies.GetValueOrDefault(a.CompanyId!.Value) ?? "", ContactName = Name(a.ContactUserId), UserName = Name(a.AssignedToUserId ?? a.CreatedByUserId),
					Bucket = a.StartAt < start ? "overdue" : a.StartAt < end ? "today" : "upcoming",
				}).ToList(),
				Total = total, PageSize = PageSize, Overdue = Of(0), DueToday = Of(1), Upcoming = Of(2),
				Users = userIds.Select(id => new SalesOptionDto { Id = id, Name = names.GetValueOrDefault(id) ?? "" }).OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList(),
			};
		}

		// ---------------------------------------------------------------- invoices

		/// <summary>The valid payments made by returns: counted in an invoice's paid amount, never money received.</summary>
		private IQueryable<BillingPayment> ReturnPayments() => repository.GetQueryable<BillingPayment>(x => !x.IsVoid && x.MethodId == BillingPaymentMethod.Return);

		public async Task<SalesInvoiceSummaryDto> InvoiceSummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var today = CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);
			var issued = BillingDocumentStatus.Issued;
			var figures = await SalesDocuments.Invoices(repository, companyId, userId).AsNoTracking().GroupBy(d => 1).Select(g => new
			{
				Count = g.Count(),
				OutstandingCount = g.Count(d => d.StatusId == issued && d.PaidAmount + d.WrittenOffAmount < d.Total),
				Outstanding = g.Sum(d => d.StatusId == issued ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
				OverdueCount = g.Count(d => d.StatusId == issued && d.PaidAmount + d.WrittenOffAmount < d.Total && d.DueDate < today),
				Overdue = g.Sum(d => d.StatusId == issued && d.DueDate < today ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m),
				Collected = g.Sum(d => d.PaidAmount),
			}).FirstOrDefaultAsync(cancellationToken);
			// What a return took off an invoice is in PaidAmount and was never received.
			var returned = await ReturnPayments().Where(x => SalesDocuments.Invoices(repository, companyId, userId).Any(d => d.Id == x.InvoiceId)).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
			return figures == null ? new SalesInvoiceSummaryDto() : new SalesInvoiceSummaryDto
			{
				Count = figures.Count, OutstandingCount = figures.OutstandingCount, Outstanding = figures.Outstanding, OverdueCount = figures.OverdueCount, Overdue = figures.Overdue,
				Collected = figures.Collected - returned,
			};
		}

		private sealed class InvoiceRow
		{
			public BillingDocument Document { get; set; } = default!;
			public int OwnerUserId { get; set; }
			public string CompanyName { get; set; } = default!;
			public string? QuoteNumber { get; set; }
		}

		public async Task<SalesInvoicePageDto> InvoicesAsync(int companyId, int userId, SalesInvoiceListQuery query, CancellationToken cancellationToken)
		{
			var today = CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);
			var documents = repository.GetQueryable<BillingDocument>().AsNoTracking();
			var rows =
				from d in SalesDocuments.Invoices(repository, companyId, userId).AsNoTracking()
				join i in repository.GetQueryable<SalesDocumentInfo>().AsNoTracking() on d.Id equals i.DocumentId
				join c in repository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
				join q0 in documents on i.QuoteId equals (int?)q0.Id into qs
				from q in qs.DefaultIfEmpty()
				select new InvoiceRow { Document = d, OwnerUserId = i.OwnerUserId, CompanyName = d.BuyerName ?? c.Name, QuoteNumber = q == null ? null : q.Number };
			var issued = BillingDocumentStatus.Issued;
			rows = query.Status switch
			{
				"draft" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Draft),
				"sent" => rows.Where(r => r.Document.StatusId == issued && r.Document.PaidAmount == 0 && r.Document.WrittenOffAmount < r.Document.Total && r.Document.DueDate >= today),
				"partial" => rows.Where(r => r.Document.StatusId == issued && r.Document.PaidAmount > 0 && r.Document.PaidAmount + r.Document.WrittenOffAmount < r.Document.Total && r.Document.DueDate >= today),
				"paid" => rows.Where(r => r.Document.StatusId == issued && r.Document.PaidAmount + r.Document.WrittenOffAmount >= r.Document.Total),
				"overdue" => rows.Where(r => r.Document.StatusId == issued && r.Document.PaidAmount + r.Document.WrittenOffAmount < r.Document.Total && r.Document.DueDate < today),
				"void" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Void),
				"unpaid" => rows.Where(r => r.Document.StatusId == issued && r.Document.PaidAmount + r.Document.WrittenOffAmount < r.Document.Total),
				"collected" => rows.Where(r => r.Document.PaidAmount > (ReturnPayments().Where(x => x.InvoiceId == r.Document.Id).Sum(x => (decimal?)x.Amount) ?? 0m)),
				_ => rows,
			};
			if (JobText.Clean(query.Search) is { } text)
			{
				var like = SalesDocuments.Like(text);
				rows = rows.Where(r => EF.Functions.ILike(EF.Functions.Collate(r.Document.Number, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(r.CompanyName, "default"), like, "\\")
					|| (r.QuoteNumber != null && EF.Functions.ILike(EF.Functions.Collate(r.QuoteNumber, "default"), like, "\\")));
			}
			var desc = query.Descending;
			var ordered = query.Sort switch
			{
				"number" => desc ? rows.OrderByDescending(r => r.Document.Number) : rows.OrderBy(r => r.Document.Number),
				"customer" => desc ? rows.OrderByDescending(r => r.CompanyName) : rows.OrderBy(r => r.CompanyName),
				"due" => desc ? rows.OrderByDescending(r => r.Document.DueDate) : rows.OrderBy(r => r.Document.DueDate),
				"total" => desc ? rows.OrderByDescending(r => r.Document.Total) : rows.OrderBy(r => r.Document.Total),
				_ => desc ? rows.OrderByDescending(r => r.Document.IssueDate) : rows.OrderBy(r => r.Document.IssueDate),
			};
			ordered = desc ? ordered.ThenByDescending(r => r.Document.Id) : ordered.ThenBy(r => r.Document.Id);
			var total = await rows.CountAsync(cancellationToken);
			var page = Math.Clamp(query.Page, 1, 1_000_000);
			var found = await ordered.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, found.Select(r => r.OwnerUserId), cancellationToken);
			return new SalesInvoicePageDto
			{
				Items = found.Select(r =>
				{
					var d = r.Document;
					return new SalesInvoiceRowDto
					{
						Id = d.Id, Number = d.Number, CompanyName = r.CompanyName, QuoteNumber = r.QuoteNumber, OwnerName = names.GetValueOrDefault(r.OwnerUserId) ?? "",
						// A draft has no issue date yet; neither has a draft that was voided.
						IssueDate = d.StatusId == BillingDocumentStatus.Draft || (d.StatusId == BillingDocumentStatus.Void && d.DueDate == null) ? null : d.IssueDate,
						DueDate = d.DueDate, Total = d.Total, Balance = DocumentRules.BalanceOf(d.StatusId, d.Total, d.PaidAmount, d.WrittenOffAmount),
						ShownStatus = DocumentRules.ShownStatus(d.StatusId, d.Total, d.PaidAmount, d.WrittenOffAmount, d.DueDate, today),
					};
				}).ToList(),
				Total = total, PageSize = PageSize, Summary = await InvoiceSummaryAsync(companyId, userId, cancellationToken),
			};
		}
	}
}
